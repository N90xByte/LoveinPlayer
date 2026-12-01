// Replaces the four old login forms (username / SMS / activation code). Pure code, no designer, no .resources file.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace player.Auth
{
    internal sealed class LicenseLoginForm : Form
    {
        private readonly bool _en;
        private readonly TextBox _key = new TextBox();
        private readonly CheckBox _remember = new CheckBox();
        private readonly Button _ok = new Button(), _cancel = new Button();
        private readonly Label _msg = new Label();

        public LicenseLoginForm(bool english)
        {
            _en = english;
            Text = english ? "Activate / Sign in" : "ورود با لایسنس";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 220);
            RightToLeft = english ? RightToLeft.No : RightToLeft.Yes;
            RightToLeftLayout = !english;
            Font = english ? new Font("Segoe UI", 10f) : (Program.pfc != null && Program.pfc.Families.Length > 0 ? new Font(Program.pfc.Families[0], 11f) : new Font("Tahoma", 10f));

            Label title = new Label
            {
                Text = english ? "Enter your license key" : "کلید لایسنس خود را وارد کنید",
                AutoSize = false, Left = 20, Top = 18, Width = 420, Height = 28,
            };
            _key.Left = 20; _key.Top = 54; _key.Width = 420; _key.RightToLeft = RightToLeft.No; _key.CharacterCasing = CharacterCasing.Upper;
            _key.Font = new Font("Consolas", 12f); _key.MaxLength = 128;
            _remember.Left = 20; _remember.Top = 92; _remember.Width = 420; _remember.Checked = true;
            _remember.Text = english ? "Remember me on this computer" : "مرا در این کامپیوتر به خاطر بسپار";
            _msg.Left = 20; _msg.Top = 122; _msg.Width = 420; _msg.Height = 40; _msg.ForeColor = Color.Firebrick;
            _ok.Text = english ? "Sign in" : "ورود"; _ok.Width = 120; _ok.Height = 32; _ok.Top = 172;
            _cancel.Text = english ? "Cancel" : "انصراف"; _cancel.Width = 120; _cancel.Height = 32; _cancel.Top = 172;
            if (english) { _ok.Left = 20; _cancel.Left = 150; } else { _ok.Left = 320; _cancel.Left = 190; }
            _ok.Click += (s, e) => DoLogin();
            _cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = _ok; CancelButton = _cancel;
            Controls.AddRange(new Control[] { title, _key, _remember, _msg, _ok, _cancel });

            string saved = AuthService.LoadSavedLicense();
            if (saved.Length > 0) _key.Text = saved;
        }

        private void DoLogin()
        {
            string k = _key.Text.Trim();
            if (k.Length == 0) { _msg.Text = _en ? "Please enter the license key." : "لطفاً کلید لایسنس را وارد کنید."; return; }
            _ok.Enabled = false; _cancel.Enabled = false; _key.Enabled = false;
            _msg.ForeColor = SystemColors.GrayText; _msg.Text = _en ? "Connecting…" : "در حال اتصال…";
            Cursor = Cursors.WaitCursor; Application.DoEvents();
            AuthResult res;
            try { res = AuthService.Login(k); }
            finally { Cursor = Cursors.Default; }

            if (res.Success)
            {
                if (_remember.Checked) AuthService.SaveLicense(k); else AuthService.ForgetLicense();
                DialogResult = DialogResult.OK; Close();
                return;
            }
            _ok.Enabled = true; _cancel.Enabled = true; _key.Enabled = true;
            _msg.ForeColor = Color.Firebrick;
            _msg.Text = Describe(res);
            if (!string.IsNullOrEmpty(res.UpdateUrl)) OfferUpdate(res.UpdateUrl);
        }

        public static string Describe(AuthResult r)
        {
            bool en = Program.IsEnglishUi;
            switch (r.Error)
            {
                case "not_configured": return r.Message;
                case "network": return (en ? "Cannot reach the server: " : "اتصال به سرور برقرار نشد: ") + r.Message;
                case "bad_server_signature":
                case "bad_server_nonce":
                case "bad_response": return DarkAuthClient.Friendly(r.Error, en);
            }
            string t = DarkAuthClient.Friendly(r.Error, en);
            if (t.StartsWith("Session ended") || t.StartsWith("نشست پایان")) t = (en ? "Sign-in failed: " : "ورود ناموفق: ") + r.Error;
            return string.IsNullOrEmpty(r.Message) ? t : t + "\n" + r.Message;
        }

        private void OfferUpdate(string url)
        {
            string q = _en ? "A newer version of the player is required. Open the download page?" : "نسخه‌ی جدیدتری از پلیر لازم است. صفحه‌ی دانلود باز شود؟";
            if (MessageBox.Show(this, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                try { Process.Start(url); } catch { }
            }
        }
    }
}
