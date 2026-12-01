// Dark KeyAuth client - port of the official DarkKeyAuth/KeyAuthClient.cs (.NET 6+) to .NET Framework 4.8 / C# 7.3.
//
// Protocol is IDENTICAL to the original client:
//   * every request is HMAC-SHA256 signed with the app secret (+ timestamp + one-time nonce),
//   * every response is ECDSA-P256 signed by YOUR server; the signature, the nonce and the action are verified here,
//     so a fake server / hosts-file redirect / replayed response cannot fake "success",
//   * a background heartbeat keeps the session alive; any definitive failure raises SessionLost.
//
// Differences caused by .NET Framework: SPKI public key is imported through CNG (ECDsaCng), Newtonsoft.Json instead of
// System.Text.Json, RNGCryptoServiceProvider instead of RandomNumberGenerator.GetBytes, manual hex.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace player.Auth
{
    public sealed class AuthResult
    {
        public bool Success;
        public string Error = "";
        public string Message = "";
        public string UpdateUrl = "";
        public string LicenseType = "";
        public DateTimeOffset? ExpireDate;      // null = lifetime
        public string Note = "";
        public IReadOnlyDictionary<string, string> Vars = new Dictionary<string, string>();
        public override string ToString() { return Success ? "ok" : Error; }
    }

    public sealed class DarkAuthClient : IDisposable
    {
        private readonly string _baseUrl, _appId, _appSecret, _version;
        private readonly HttpClient _http;
        private readonly ECDsa _serverKey;
        private readonly string _hwid;
        private long _clockOffset;                 // server_time - local_time (seconds), learned from signed replies
        private volatile string _sessionId;
        private long _seq;
        private int _interval = 60;
        private CancellationTokenSource _cts;
        private DateTimeOffset _lastBeatOk;

        /// <summary>Raised on a thread-pool thread when the session ends: banned, expired, kicked, timeout...</summary>
        public event Action<string> SessionLost;
        public bool IsAuthenticated { get { return _sessionId != null; } }
        public string Hwid { get { return _hwid; } }
        public IReadOnlyDictionary<string, string> Vars { get; private set; }
        public AuthResult LastLogin { get; private set; }

        private static readonly HashSet<string> Fatal = new HashSet<string>
        {
            "session_not_found", "session_invalid", "license_banned", "license_paused", "expired", "blacklisted",
            "app_not_found", "bad_signature", "kicked", "hwid_reset", "app_disabled",
        };

        public static string Friendly(string reason, bool english)
        {
            switch (reason)
            {
                case "kicked": return english ? "The administrator disconnected your session." : "مدیر، نشست شما را قطع کرد.";
                case "hwid_reset": return english ? "Your HWID was reset by the administrator. Please log in again." : "سخت‌افزار (HWID) شما توسط مدیر ریست شد. دوباره وارد شوید.";
                case "blacklisted": return english ? "You have been blacklisted." : "دسترسی شما مسدود شده است.";
                case "license_banned": return english ? "Your license has been banned." : "لایسنس شما مسدود (Ban) شده است.";
                case "license_paused": return english ? "Your license is paused." : "لایسنس شما موقتاً متوقف شده است.";
                case "expired": return english ? "Your license has expired." : "لایسنس شما منقضی شده است.";
                case "app_disabled": return english ? "This application is currently disabled." : "این نرم‌افزار موقتاً غیرفعال است.";
                case "timeout": return english ? "Lost connection to the server." : "ارتباط با سرور قطع شد.";
                case "bad_server_signature":
                case "bad_server_nonce":
                case "bad_response": return english ? "Invalid reply from the server (blocked, wrong server or tampered)." : "پاسخ نامعتبر از سرور (اتصال مسدود، سرور اشتباه یا دستکاری‌شده).";
                default: return english ? "Session ended (" + reason + ")." : "نشست پایان یافت (" + reason + ").";
            }
        }

        public DarkAuthClient(string baseUrl, string appId, string appSecret, string serverPublicKeyBase64, string version)
        {
            if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret) || string.IsNullOrWhiteSpace(serverPublicKeyBase64))
                throw new ArgumentException("BaseUrl, AppId, AppSecret and ServerPublicKey are required");
            _baseUrl = baseUrl; _appId = appId; _appSecret = appSecret; _version = version;
            _serverKey = ImportSpkiP256(Convert.FromBase64String(serverPublicKeyBase64));
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(12), BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/") };
            _hwid = Hwid_Default();
            Vars = new Dictionary<string, string>();
        }

        // ---------------------------------------------------------------- public API
        public async Task<AuthResult> InitAsync()
        {
            Reply r = await CallAsync("init", new[] { _appId, _version }, new Dictionary<string, object> { { "version", _version } }).ConfigureAwait(false);
            return ToResult(r, false);
        }

        public async Task<AuthResult> LoginAsync(string licenseKey)
        {
            licenseKey = (licenseKey ?? "").Trim().ToUpperInvariant();
            Reply r = await CallAsync("validate", new[] { _appId, licenseKey, _hwid, _version },
                new Dictionary<string, object> { { "license_key", licenseKey }, { "hwid", _hwid }, { "version", _version } }).ConfigureAwait(false);
            AuthResult res = ToResult(r, true);
            if (res.Success)
            {
                _sessionId = (string)r.Data["session_id"];
                _seq = 0;
                JToken hi = r.Data["heartbeat_interval"];
                _interval = Clamp(hi != null && hi.Type == JTokenType.Integer ? (int)hi : 60, 20, 300);
                _lastBeatOk = DateTimeOffset.UtcNow;
                Vars = res.Vars;
                LastLogin = res;
                StartHeartbeat();
            }
            return res;
        }

        public async Task LogoutAsync()
        {
            string sid = _sessionId;
            StopHeartbeat();
            _sessionId = null;
            Vars = new Dictionary<string, string>();
            if (sid == null) return;
            try { await CallAsync("logout", new[] { _appId, sid }, new Dictionary<string, object> { { "session_id", sid } }).ConfigureAwait(false); }
            catch { /* best effort */ }
        }

        public void Dispose() { StopHeartbeat(); _http.Dispose(); _serverKey.Dispose(); }

        private static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // ---------------------------------------------------------------- protocol
        private sealed class Reply
        {
            public bool Ok; public string Error = ""; public string Message = ""; public string UpdateUrl = "";
            public JObject Data; public bool Verified; public long ServerTs;
        }

        private static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static JObject ParseObject(string text)
        {
            using (StringReader sr = new StringReader(text))
            using (JsonTextReader jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(jr);
        }

        private async Task<Reply> CallAsync(string action, string[] signFields, Dictionary<string, object> body, bool retried = false)
        {
            long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + _clockOffset;
            byte[] nb = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(nb);
            string nonce = Hex(nb);

            List<string> parts = new List<string> { action };
            parts.AddRange(signFields);
            parts.Add(ts.ToString(CultureInfo.InvariantCulture));
            parts.Add(nonce);
            string sign;
            using (HMACSHA256 h = new HMACSHA256(Encoding.UTF8.GetBytes(_appSecret)))
                sign = Hex(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", parts))));

            Dictionary<string, object> payload = new Dictionary<string, object>(body);
            payload["app_id"] = _appId; payload["ts"] = ts; payload["nonce"] = nonce; payload["sign"] = sign;

            string text;
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "api/client/" + action))
            {
                req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
                using (HttpResponseMessage resp = await _http.SendAsync(req).ConfigureAwait(false))
                    text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }

            Reply reply = Parse(text, nonce, action);
            if (reply.Verified && reply.Error == "clock_skew" && !retried)
            {
                _clockOffset = reply.ServerTs - DateTimeOffset.UtcNow.ToUnixTimeSeconds();   // trusted: signature verified
                return await CallAsync(action, signFields, body, true).ConfigureAwait(false);
            }
            return reply;
        }

        private Reply Parse(string text, string nonce, string action)
        {
            try
            {
                JObject env = ParseObject(text);
                string payload = (string)env["payload"];
                byte[] sig = Convert.FromBase64String((string)env["sig"]);
                // ECDsa.VerifyData expects IEEE P1363 (r||s) - exactly what the Worker produces.
                if (!_serverKey.VerifyData(Encoding.UTF8.GetBytes(payload), sig, HashAlgorithmName.SHA256))
                    return new Reply { Error = "bad_server_signature" };
                JObject p = ParseObject(payload);
                if ((string)p["nonce"] != nonce || (string)p["action"] != action) return new Reply { Error = "bad_server_nonce" };
                long sts = (long)p["ts"];
                bool ok = (bool)p["ok"];
                Reply r = new Reply { Ok = ok, Verified = true, ServerTs = sts };
                if (ok) r.Data = (JObject)p["data"];
                else
                {
                    JToken e = p["error"], m = p["message"], u = p["update_url"], ex = p["expire_date"];
                    r.Error = e != null && e.Type == JTokenType.String ? (string)e : "error";
                    r.Message = m != null && m.Type == JTokenType.String ? (string)m : "";
                    r.UpdateUrl = u != null && u.Type == JTokenType.String ? (string)u : "";
                    if (ex != null && ex.Type == JTokenType.String) r.Message = (string)ex;
                }
                return r;
            }
            catch { return new Reply { Error = "bad_response" }; }
        }

        private static AuthResult ToResult(Reply r, bool login)
        {
            if (!r.Ok) return new AuthResult { Success = false, Error = r.Error, Message = r.Message, UpdateUrl = r.UpdateUrl };
            Dictionary<string, string> vars = new Dictionary<string, string>();
            JObject v = r.Data["vars"] as JObject;
            if (v != null)
                foreach (JProperty kv in v.Properties())
                    vars[kv.Name] = kv.Value.Type == JTokenType.String ? (string)kv.Value : (kv.Value.Type == JTokenType.Null ? "" : kv.Value.ToString(Formatting.None));
            if (!login) return new AuthResult { Success = true, Vars = vars };

            JObject lic = (JObject)r.Data["license"];
            DateTimeOffset? exp = null;
            JToken e = lic["expire_date"];
            if (e != null && e.Type == JTokenType.String)
                exp = DateTimeOffset.Parse((string)e, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            JToken n = lic["note"];
            return new AuthResult
            {
                Success = true, Vars = vars, ExpireDate = exp,
                LicenseType = (string)lic["type"] ?? "",
                Note = n != null && n.Type == JTokenType.String ? (string)n : "",
            };
        }

        // ---------------------------------------------------------------- heartbeat
        private void StartHeartbeat()
        {
            StopHeartbeat();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            Task.Run(() => HeartbeatLoop(ct));
        }

        private void StopHeartbeat() { try { if (_cts != null) _cts.Cancel(); } catch { } _cts = null; }

        private async Task HeartbeatLoop(CancellationToken ct)
        {
            Random rnd = new Random();
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(_interval * (0.9 + rnd.NextDouble() * 0.2)), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                string sid = _sessionId;
                if (sid == null) return;
                try
                {
                    long seq = Interlocked.Increment(ref _seq);
                    Reply r = await CallAsync("heartbeat", new[] { _appId, sid, _hwid, seq.ToString(CultureInfo.InvariantCulture) },
                        new Dictionary<string, object> { { "session_id", sid }, { "hwid", _hwid }, { "seq", seq } }).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) return;
                    if (r.Ok)
                    {
                        _lastBeatOk = DateTimeOffset.UtcNow;
                        JToken hi = r.Data["heartbeat_interval"];
                        if (hi != null && hi.Type == JTokenType.Integer) _interval = Clamp((int)hi, 20, 300);
                        continue;
                    }
                    if (Fatal.Contains(r.Error)) { Lose(r.Error); return; }
                }
                catch (OperationCanceledException) { return; }
                catch { /* network hiccup: tolerated below */ }
                if (DateTimeOffset.UtcNow - _lastBeatOk > TimeSpan.FromSeconds(_interval * 3 + 30)) { Lose("timeout"); return; }
            }
        }

        private void Lose(string reason)
        {
            _sessionId = null;
            Vars = new Dictionary<string, string>();
            StopHeartbeat();
            Action<string> h = SessionLost;
            if (h != null) h(reason);
        }

        // ---------------------------------------------------------------- SPKI (P-256) -> ECDsa via CNG
        private static ECDsa ImportSpkiP256(byte[] spki)
        {
            // SubjectPublicKeyInfo for P-256 ends with 0x04 || X(32) || Y(32)
            byte[] oid = { 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07 };   // prime256v1
            if (spki.Length < 65 || spki[spki.Length - 65] != 0x04 || IndexOf(spki, oid) < 0)
                throw new ArgumentException("ServerPublicKey must be a base64 SPKI P-256 key.");
            byte[] blob = new byte[8 + 64];
            blob[0] = 0x45; blob[1] = 0x43; blob[2] = 0x53; blob[3] = 0x31;      // "ECS1" = BCRYPT_ECDSA_PUBLIC_P256_MAGIC
            blob[4] = 32;                                                        // key length (LE uint32)
            Buffer.BlockCopy(spki, spki.Length - 64, blob, 8, 64);
            return new ECDsaCng(CngKey.Import(blob, CngKeyBlobFormat.EccPublicBlob));
        }

        private static int IndexOf(byte[] hay, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++) if (hay[i + j] != needle[j]) { ok = false; break; }
                if (ok) return i;
            }
            return -1;
        }

        // ---------------------------------------------------------------- hardware id (same recipe as the official client)
        private static readonly string[] Junk = { "to be filled", "default string", "none", "not specified", "not applicable", "system serial", "o.e.m", "0000000000", "ffffffff", "unknown" };

        private static bool Good(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Trim().Length < 4) return false;
            foreach (string j in Junk) if (s.IndexOf(j, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        private static string Hwid_Default()
        {
            List<string> parts = new List<string>();
            Action<string, string> add = (tag, v) => { if (Good(v)) parts.Add(tag + ":" + v.Trim().ToLowerInvariant()); };
            try
            {
                using (Microsoft.Win32.RegistryKey hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (Microsoft.Win32.RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    add("mg", k == null ? null : k.GetValue("MachineGuid") as string);
                add("bios", Wmi("SELECT UUID FROM Win32_ComputerSystemProduct", "UUID"));
                add("board", Wmi("SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber"));
                add("cpu", Wmi("SELECT ProcessorId FROM Win32_Processor", "ProcessorId"));
            }
            catch { }
            if (parts.Count == 0) parts.Add("fallback:" + Environment.MachineName + Environment.UserName);
            parts.Sort(StringComparer.Ordinal);
            using (SHA256 sha = SHA256.Create())
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes("dk2|" + string.Join("|", parts))));
        }

        private static string Wmi(string query, string prop)
        {
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher(query))
                using (System.Management.ManagementObjectCollection c = s.Get())
                    foreach (System.Management.ManagementBaseObject o in c)
                    {
                        object v = o[prop];
                        return v == null ? null : v.ToString();
                    }
            }
            catch { }
            return null;
        }
    }
}
