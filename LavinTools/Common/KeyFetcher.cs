// Logs in with the user's LICENSE KEY (server details are compiled in from darkkeyauth.config.txt by build.bat)
// and reads the video master key variable ("video_key", or "video_key_<productId>" first).
using System;
using System.Threading.Tasks;
using DarkKeyAuth;

namespace LavinTools
{
    public sealed class KeyMissingException : Exception { public KeyMissingException(string m) : base(m) { } }

    public static class KeyFetcher
    {
        public static async Task<string> FetchAsync(string licenseKey, string productId)
        {
            if (!AuthConfig.IsConfigured)
                throw new InvalidOperationException("این برنامه با اطلاعات سرور ساخته نشده است. فایل darkkeyauth.config.txt را پر کنید و build.bat را دوباره اجرا کنید.");
            using (var client = new KeyAuthClient(new KeyAuthOptions
            {
                BaseUrl = AuthConfig.BaseUrl, AppId = AuthConfig.AppId, AppSecret = AuthConfig.AppSecret,
                ServerPublicKey = AuthConfig.ServerPublicKey, Version = "1.0.0",
            }))
            {
                var init = await client.InitAsync();
                if (!init.Success) throw new InvalidOperationException("Init: " + init.Error + " " + init.Message);
                var login = await client.LoginAsync(licenseKey);
                if (!login.Success) throw new InvalidOperationException("Login: " + login.Error + " " + login.Message);
                try
                {
                    string v;
                    if (!string.IsNullOrWhiteSpace(productId) && login.Vars.TryGetValue(AuthConfig.KeyVarName + "_" + productId.Trim(), out v) && !string.IsNullOrEmpty(v)) return v;
                    if (login.Vars.TryGetValue(AuthConfig.KeyVarName, out v) && !string.IsNullOrEmpty(v)) return v;
                    throw new KeyMissingException("متغیر «" + AuthConfig.KeyVarName + "» در پنل DarkKeyAuth برای این App پیدا نشد.");
                }
                finally { await client.LogoutAsync(); }
            }
        }
    }
}
