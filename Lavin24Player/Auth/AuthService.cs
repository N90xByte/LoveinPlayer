// Single place that owns the DarkKeyAuth session of the player.
//  * Login is synchronous from the caller's point of view (the old code was synchronous too) but never blocks on the
//    UI SynchronizationContext (all awaits inside the client use ConfigureAwait(false)).
//  * The license key can be remembered (checkbox) - stored with Windows DPAPI, current user only.
//  * The video master key lives ONLY in memory and only while the session is alive.
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace player.Auth
{
    internal static class AuthService
    {
        private static DarkAuthClient _client;
        private static AuthResult _login;
        private static string _licenseKey = "";
        private static readonly object _lock = new object();

        /// <summary>Raised on a thread-pool thread when the server ends the session (ban / expire / kick / timeout).</summary>
        public static event Action<string> SessionLost;

        public static bool IsLoggedIn { get { DarkAuthClient c = _client; return c != null && c.IsAuthenticated; } }
        public static AuthResult Info { get { return _login; } }
        public static string Version
        {
            get
            {
                try { return System.Diagnostics.FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).ProductVersion; }
                catch { return "1.0.0"; }
            }
        }

        public static string MaskedLicense
        {
            get
            {
                string k = _licenseKey ?? "";
                if (k.Length <= 8) return k.Length == 0 ? "-" : new string('*', k.Length);
                return k.Substring(0, 4) + new string('*', k.Length - 8) + k.Substring(k.Length - 4);
            }
        }

        /// <summary>Contact the server, init + login. Returns the result (never throws for network errors).</summary>
        public static AuthResult Login(string licenseKey)
        {
            if (!AuthConfig.IsConfigured)
                return new AuthResult { Error = "not_configured", Message = "AuthConfig.cs is not filled in (BaseUrl / AppId / AppSecret / ServerPublicKey)." };
            lock (_lock)
            {
                Shutdown();
                try
                {
                    // Task.Run => no UI context captured => no deadlock when called from the UI thread
                    return Task.Run(() => LoginAsync(licenseKey)).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    return new AuthResult { Error = "network", Message = ex.Message };
                }
            }
        }

        private static async Task<AuthResult> LoginAsync(string licenseKey)
        {
            DarkAuthClient c = new DarkAuthClient(AuthConfig.BaseUrl, AuthConfig.AppId, AuthConfig.AppSecret, AuthConfig.ServerPublicKey, Version);
            AuthResult init = await c.InitAsync().ConfigureAwait(false);
            if (!init.Success) { c.Dispose(); return init; }
            AuthResult res = await c.LoginAsync(licenseKey).ConfigureAwait(false);
            if (!res.Success) { c.Dispose(); return res; }
            c.SessionLost += OnLost;
            _client = c; _login = res; _licenseKey = (licenseKey ?? "").Trim().ToUpperInvariant();
            return res;
        }

        private static void OnLost(string reason)
        {
            ClearSession();
            Action<string> h = SessionLost;
            if (h != null) h(reason);
        }

        public static void Logout()
        {
            lock (_lock)
            {
                DarkAuthClient c = _client;
                if (c != null) { try { Task.Run(() => c.LogoutAsync()).Wait(3000); } catch { } }
                Shutdown();
            }
        }

        private static void Shutdown()
        {
            DarkAuthClient c = _client;
            ClearSession();
            if (c != null) { try { c.Dispose(); } catch { } }
        }

        private static void ClearSession() { _client = null; _login = null; _licenseKey = ""; }

        // ---------------------------------------------------------------- what the server delivers after login
        /// <summary>Master key for a file. Tries "video_key_&lt;productId&gt;" first, then "video_key". Null = not available.</summary>
        public static string GetVideoKey(string productId)
        {
            AuthResult r = _login;
            if (r == null || !IsLoggedIn) return null;
            string v;
            if (!string.IsNullOrEmpty(productId) && r.Vars.TryGetValue(AuthConfig.KeyVarName + "_" + productId, out v) && !string.IsNullOrEmpty(v)) return v;
            if (r.Vars.TryGetValue(AuthConfig.KeyVarName, out v) && !string.IsNullOrEmpty(v)) return v;
            return null;
        }

        public static string GetWatermarkJson()
        {
            AuthResult r = _login;
            string v;
            if (r != null && r.Vars.TryGetValue(AuthConfig.WatermarkVarName, out v) && !string.IsNullOrWhiteSpace(v)) return v;
            return null;
        }

        // ---------------------------------------------------------------- remember-me (DPAPI)
        private const string RegPath = @"SOFTWARE\Lavin24Player";
        private const string RegValue = "lic2";

        public static string LoadSavedLicense()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath))
                {
                    string b64 = k == null ? null : k.GetValue(RegValue) as string;
                    if (string.IsNullOrEmpty(b64)) return "";
                    return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(b64), null, DataProtectionScope.CurrentUser));
                }
            }
            catch { return ""; }
        }

        public static void SaveLicense(string licenseKey)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegPath))
                    k.SetValue(RegValue, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(licenseKey), null, DataProtectionScope.CurrentUser)));
            }
            catch { }
        }

        public static void ForgetLicense()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath, true)) { if (k != null) k.DeleteValue(RegValue, false); } }
            catch { }
        }
    }
}
