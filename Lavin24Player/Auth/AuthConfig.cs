// >>> FILL IN THESE 4 VALUES (from your DarkKeyAuth panel: Apps -> your app, and Settings -> public key) <<<
// Then rebuild the player. See docs\01-راهنمای-نصب.md
namespace player.Auth
{
    internal static class AuthConfig
    {
        public const string BaseUrl = "https://dark-keyauth.YOUR-SUBDOMAIN.workers.dev";
        public const string AppId = "PASTE_APP_ID";
        public const string AppSecret = "PASTE_APP_SECRET";
        public const string ServerPublicKey = "PASTE_PUBLIC_KEY_BASE64";

        /// <summary>App variable (panel -> your app -> Variables) holding the master key used by LavinEncrypter.
        /// If a file carries a product id, "video_key_&lt;productId&gt;" is tried first, then "video_key".</summary>
        public const string KeyVarName = "video_key";

        /// <summary>Optional app variable: watermark JSON (same fields the old server sent as "su").</summary>
        public const string WatermarkVarName = "watermark";

        public static bool IsConfigured
        {
            get
            {
                return !BaseUrl.Contains("YOUR-SUBDOMAIN") && !AppId.StartsWith("PASTE_") &&
                       !AppSecret.StartsWith("PASTE_") && !ServerPublicKey.StartsWith("PASTE_");
            }
        }
    }
}
