// Per-user settings of the two tools (stored in %AppData%\LavinTools\settings.json).
// Secrets (app secret, license key, remembered video key) are protected with Windows DPAPI (current user only).
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LavinTools
{
    public sealed class ToolSettings
    {
        // Convenience
        public string RememberedLicenseProtected { get; set; } = "";
        public string RememberedLegacyKeyProtected { get; set; } = "";
        public string ProductId { get; set; } = "";
        public string OutputDir { get; set; } = "";

        private static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LavinTools");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }

        public static ToolSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<ToolSettings>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new ToolSettings();
            }
            catch { }
            return new ToolSettings();
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8); }
            catch { }
        }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try { return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }

        public static string Unprotect(string protectedB64)
        {
            if (string.IsNullOrEmpty(protectedB64)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedB64), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }
    }
}
