// Dark KeyAuth client v3  —  .NET 6+ (Windows / Linux / macOS)
//
//  * Every request is HMAC-SHA256 signed with your app secret (+ timestamp + one-time nonce).
//  * Every response is ECDSA-P256 signed by YOUR server. This client verifies it with the embedded
//    public key and checks that the nonce matches the request, so a fake server, a replayed response
//    or a hosts-file redirect cannot fake "success".  (Certificate pinning is therefore optional.)
//  * Heartbeats run in the background with a replay counter. Any definitive failure raises SessionLost.
//
//  IMPORTANT: a client-side "if (authenticated)" check can always be patched by a determined cracker.
//  For real protection deliver something your software NEEDS from the server after login
//  (Vars: download URLs, keys, config) — see README "Hardening".
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DarkKeyAuth
{
    public sealed class KeyAuthOptions
    {
        public string BaseUrl { get; set; } = "";          // e.g. https://dark-keyauth.yourname.workers.dev
        public string AppId { get; set; } = "";            // from the panel -> Apps
        public string AppSecret { get; set; } = "";        // from the panel -> Apps
        public string ServerPublicKey { get; set; } = "";  // base64 SPKI printed by `npm run setup` / panel -> Settings
        public string Version { get; set; } = "1.0.0";     // your app version (for min_version checks)
        public Func<string>? HwidProvider { get; set; }    // override the built-in hardware id if you want
        public TimeSpan HttpTimeout { get; set; } = TimeSpan.FromSeconds(12);
    }

    public sealed class AuthResult
    {
        public bool Success { get; init; }
        public string Error { get; init; } = "";
        public string Message { get; init; } = "";
        public string UpdateUrl { get; init; } = "";
        public string LicenseType { get; init; } = "";
        public DateTimeOffset? ExpireDate { get; init; }       // null = lifetime
        public string Note { get; init; } = "";
        public IReadOnlyDictionary<string, string> Vars { get; init; } = new Dictionary<string, string>();
        public override string ToString() => Success ? "ok" : Error;
    }

    public sealed class KeyAuthClient : IDisposable
    {
        private readonly KeyAuthOptions _o;
        private readonly HttpClient _http;
        private readonly ECDsa _serverKey = ECDsa.Create();
        private readonly string _hwid;
        private long _clockOffset;                // server_time - local_time (seconds), learned from signed replies
        private string? _sessionId;
        private long _seq;
        private int _interval = 60;
        private CancellationTokenSource? _cts;
        private DateTimeOffset _lastBeatOk;

        /// <summary>Raised (on a thread-pool thread) when the session ends: banned, expired, kicked, timeout...</summary>
        public event Action<string>? SessionLost;
        public bool IsAuthenticated => _sessionId != null;
        public string Hwid => _hwid;
        public IReadOnlyDictionary<string, string> Vars { get; private set; } = new Dictionary<string, string>();

        // Errors that end a session for good. Everything else is treated as transient.
        private static readonly HashSet<string> Fatal = new()
        {
            "session_not_found", "session_invalid", "license_banned", "license_paused", "expired", "blacklisted", "app_not_found", "bad_signature", "kicked", "hwid_reset", "app_disabled",
        };

        /// <summary>Human-readable text for a SessionLost reason (show it in a warning MessageBox).</summary>
        public static string Friendly(string reason) => reason switch
        {
            "kicked" => "The administrator disconnected your session.",
            "hwid_reset" => "Your HWID was reset by the administrator. Please log in again.",
            "blacklisted" => "You have been blacklisted.",
            "license_banned" => "Your license has been banned.",
            "license_paused" => "Your license is paused.",
            "expired" => "Your license has expired.",
            "app_disabled" => "This application is currently disabled.",
            "timeout" => "Lost connection to the server.",
            _ => "Session ended (" + reason + ").",
        };

        public KeyAuthClient(KeyAuthOptions o)
        {
            if (string.IsNullOrWhiteSpace(o.BaseUrl) || string.IsNullOrWhiteSpace(o.AppId) || string.IsNullOrWhiteSpace(o.AppSecret) || string.IsNullOrWhiteSpace(o.ServerPublicKey))
                throw new ArgumentException("BaseUrl, AppId, AppSecret and ServerPublicKey are required");
            _o = o;
            _serverKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(o.ServerPublicKey), out _);
            _http = new HttpClient { Timeout = o.HttpTimeout, BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/") };
            _hwid = (o.HwidProvider ?? Hwid_Default)();
        }

        // ------------------------------------------------------------------ public API
        public async Task<AuthResult> InitAsync(CancellationToken ct = default)
        {
            var r = await CallAsync("init", new[] { _o.AppId, _o.Version }, new Dictionary<string, object> { ["version"] = _o.Version }, ct);
            return ToResult(r, login: false);
        }

        public async Task<AuthResult> LoginAsync(string licenseKey, CancellationToken ct = default)
        {
            licenseKey = (licenseKey ?? "").Trim().ToUpperInvariant();
            var r = await CallAsync("validate", new[] { _o.AppId, licenseKey, _hwid, _o.Version },
                new Dictionary<string, object> { ["license_key"] = licenseKey, ["hwid"] = _hwid, ["version"] = _o.Version }, ct);
            var res = ToResult(r, login: true);
            if (res.Success)
            {
                _sessionId = r.Data.GetProperty("session_id").GetString();
                _seq = 0;
                _interval = Math.Clamp(r.Data.TryGetProperty("heartbeat_interval", out var hi) ? hi.GetInt32() : 60, 20, 300);
                _lastBeatOk = DateTimeOffset.UtcNow;
                Vars = res.Vars;
                StartHeartbeat();
            }
            return res;
        }

        public async Task LogoutAsync()
        {
            var sid = _sessionId;
            StopHeartbeat();
            _sessionId = null;
            if (sid == null) return;
            try { await CallAsync("logout", new[] { _o.AppId, sid }, new Dictionary<string, object> { ["session_id"] = sid }, CancellationToken.None); } catch { /* best effort */ }
        }

        public void Dispose() { StopHeartbeat(); _http.Dispose(); _serverKey.Dispose(); }

        // ------------------------------------------------------------------ protocol
        private sealed class Reply
        {
            public bool Ok; public string Error = ""; public string Message = ""; public string UpdateUrl = "";
            public JsonElement Data; public bool Verified; public long ServerTs;
        }

        private static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

        /// <param name="signFields">fields that go into the HMAC between the action and ts|nonce (order matters).</param>
        private async Task<Reply> CallAsync(string action, string[] signFields, Dictionary<string, object> body, CancellationToken ct, bool retried = false)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + _clockOffset;
            string nonce = Hex(RandomNumberGenerator.GetBytes(16));
            var parts = new List<string> { action };
            parts.AddRange(signFields);
            parts.Add(ts.ToString(CultureInfo.InvariantCulture));
            parts.Add(nonce);
            string sign;
            using (var h = new HMACSHA256(Encoding.UTF8.GetBytes(_o.AppSecret)))
                sign = Hex(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", parts))));

            body["app_id"] = _o.AppId; body["ts"] = ts; body["nonce"] = nonce; body["sign"] = sign;
            using var req = new HttpRequestMessage(HttpMethod.Post, "api/client/" + action) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            var reply = Parse(text, nonce, action);
            if (reply.Verified && reply.Error == "clock_skew" && !retried)
            {
                _clockOffset = reply.ServerTs - DateTimeOffset.UtcNow.ToUnixTimeSeconds(); // trusted: signature verified
                return await CallAsync(action, signFields, body.Where(k => k.Key is not ("app_id" or "ts" or "nonce" or "sign")).ToDictionary(k => k.Key, k => k.Value), ct, true);
            }
            return reply;
        }

        private Reply Parse(string text, string nonce, string action)
        {
            try
            {
                using var env = JsonDocument.Parse(text);
                string payload = env.RootElement.GetProperty("payload").GetString()!;
                byte[] sig = Convert.FromBase64String(env.RootElement.GetProperty("sig").GetString()!);
                // ECDsa.VerifyData expects IEEE P1363 (r||s) — exactly what the Worker produces.
                if (!_serverKey.VerifyData(Encoding.UTF8.GetBytes(payload), sig, HashAlgorithmName.SHA256))
                    return new Reply { Error = "bad_server_signature" };
                var p = JsonDocument.Parse(payload).RootElement.Clone();
                if (p.GetProperty("nonce").GetString() != nonce || p.GetProperty("action").GetString() != action)
                    return new Reply { Error = "bad_server_nonce" };
                long sts = p.GetProperty("ts").GetInt64();
                bool ok = p.GetProperty("ok").GetBoolean();
                var r = new Reply { Ok = ok, Verified = true, ServerTs = sts };
                if (ok) r.Data = p.GetProperty("data").Clone();
                else
                {
                    r.Error = p.TryGetProperty("error", out var e) ? e.GetString() ?? "error" : "error";
                    r.Message = p.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                    r.UpdateUrl = p.TryGetProperty("update_url", out var u) ? u.GetString() ?? "" : "";
                    if (p.TryGetProperty("expire_date", out var ex) && ex.ValueKind == JsonValueKind.String) r.Message = ex.GetString() ?? "";
                }
                return r;
            }
            catch { return new Reply { Error = "bad_response" }; }
        }

        private AuthResult ToResult(Reply r, bool login)
        {
            if (!r.Ok) return new AuthResult { Success = false, Error = r.Error, Message = r.Message, UpdateUrl = r.UpdateUrl };
            var vars = new Dictionary<string, string>();
            if (r.Data.TryGetProperty("vars", out var v) && v.ValueKind == JsonValueKind.Object)
                foreach (var kv in v.EnumerateObject()) vars[kv.Name] = kv.Value.GetString() ?? "";
            if (!login) return new AuthResult { Success = true, Vars = vars };
            var lic = r.Data.GetProperty("license");
            DateTimeOffset? exp = lic.TryGetProperty("expire_date", out var e) && e.ValueKind == JsonValueKind.String
                ? DateTimeOffset.Parse(e.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : null;
            return new AuthResult
            {
                Success = true, Vars = vars, ExpireDate = exp,
                LicenseType = lic.GetProperty("type").GetString() ?? "",
                Note = lic.TryGetProperty("note", out var n) ? n.GetString() ?? "" : "",
            };
        }

        // ------------------------------------------------------------------ heartbeat
        private void StartHeartbeat()
        {
            StopHeartbeat();
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => HeartbeatLoop(_cts.Token));
        }
        private void StopHeartbeat() { try { _cts?.Cancel(); } catch { } _cts = null; }

        private async Task HeartbeatLoop(CancellationToken ct)
        {
            var rnd = new Random();
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(_interval * (0.9 + rnd.NextDouble() * 0.2)), ct); } catch { return; }
                var sid = _sessionId;
                if (sid == null) return;
                try
                {
                    long seq = Interlocked.Increment(ref _seq);
                    var r = await CallAsync("heartbeat", new[] { _o.AppId, sid, _hwid, seq.ToString(CultureInfo.InvariantCulture) },
                        new Dictionary<string, object> { ["session_id"] = sid, ["hwid"] = _hwid, ["seq"] = seq }, ct);
                    if (r.Ok)
                    {
                        _lastBeatOk = DateTimeOffset.UtcNow;
                        if (r.Data.TryGetProperty("heartbeat_interval", out var hi)) _interval = Math.Clamp(hi.GetInt32(), 20, 300);
                        continue;
                    }
                    if (Fatal.Contains(r.Error)) { Lose(r.Error); return; }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch { /* network hiccup: tolerated below */ }
                if (DateTimeOffset.UtcNow - _lastBeatOk > TimeSpan.FromSeconds(_interval * 3 + 30)) { Lose("timeout"); return; }
            }
        }

        private void Lose(string reason)
        {
            _sessionId = null;
            Vars = new Dictionary<string, string>();
            StopHeartbeat();
            SessionLost?.Invoke(reason);
        }

        // ------------------------------------------------------------------ hardware id
        // SHA-256 over stable identifiers. Junk values ("To Be Filled By O.E.M.", all zeros...) are ignored.
        // Deliberately NOT included: volume serial / disk format dependent values (they change on reinstall).
        private static readonly string[] Junk = { "to be filled", "default string", "none", "not specified", "not applicable", "system serial", "o.e.m", "0000000000", "ffffffff", "unknown" };
        private static bool Good(string? s) => !string.IsNullOrWhiteSpace(s) && s!.Trim().Length >= 4 && !Junk.Any(j => s.Contains(j, StringComparison.OrdinalIgnoreCase));

        private static string Hwid_Default()
        {
            var parts = new List<string>();
            void Add(string tag, string? v) { if (Good(v)) parts.Add(tag + ":" + v!.Trim().ToLowerInvariant()); }
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                    Add("mg", k?.GetValue("MachineGuid") as string);
                    Add("bios", Wmi("SELECT UUID FROM Win32_ComputerSystemProduct", "UUID"));
                    Add("board", Wmi("SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber"));
                    Add("cpu", Wmi("SELECT ProcessorId FROM Win32_Processor", "ProcessorId"));
                }
                else
                {
                    foreach (var f in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id", "/sys/class/dmi/id/product_uuid" })
                        if (File.Exists(f)) { try { Add("id", File.ReadAllText(f)); } catch { } }
                }
            }
            catch { }
            if (parts.Count == 0) parts.Add("fallback:" + Environment.MachineName + Environment.UserName);
            parts.Sort(StringComparer.Ordinal);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("dk2|" + string.Join("|", parts)))).ToLowerInvariant();
        }

        // WMI is optional: add the NuGet package `System.Management` (Windows). Without it only MachineGuid is used.
        private static string? Wmi(string query, string prop)
        {
#if WMI
            try
            {
                using var s = new System.Management.ManagementObjectSearcher(query);
                foreach (var o in s.Get()) return o[prop]?.ToString();
            }
            catch { }
#endif
            return null;
        }
    }
}
