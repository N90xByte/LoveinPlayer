// One window used by both tools (mode = Encrypt / Decrypt). Pure code, no designer files.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LavinCrypt;

namespace LavinTools
{
    public enum ToolMode { Encrypt, Decrypt }

    public sealed class BatchToolForm : Form
    {
        private static readonly string[] VideoExt = { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".mpg", ".mpeg", ".3gp", ".m4v", ".webm", ".ts", ".ivf", ".wmd", ".ogv" };

        private readonly ToolMode _mode;
        private readonly ToolSettings _cfg = ToolSettings.Load();
        private string _masterKey;
        private readonly TextBox _key = new TextBox(), _legacyKey = new TextBox(), _product = new TextBox(), _out = new TextBox(), _log = new TextBox();
        private readonly CheckBox _show = new CheckBox(), _remember = new CheckBox(), _verify = new CheckBox(), _overwrite = new CheckBox();
        private readonly ListView _list = new ListView();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly Label _status = new Label();
        private readonly Button _start = new Button(), _cancel = new Button();
        private readonly List<Control> _lockWhileBusy = new List<Control>();
        private CancellationTokenSource _cts;
        private bool _busy;

        public BatchToolForm(ToolMode mode)
        {
            _mode = mode;
            bool enc = mode == ToolMode.Encrypt;
            Text = enc ? "Lavin Encrypter — رمزنگار ویدیو (.enc)" : "Lavin Decrypter — رمزگشای ویدیو (.enc)";
            Font = new Font("Tahoma", 9.5f);
            RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
            ClientSize = new Size(900, 700); MinimumSize = new Size(820, 620);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            DragEnter += (s, e) => { if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (!_busy) AddPaths((string[])e.Data.GetData(DataFormats.FileDrop)); };

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // ---------------- top: key + options ----------------
            var top = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            top.Controls.Add(new Label
            {
                Text = enc ? "فایل‌های ویدیویی را بکشید و رها کنید (یا دکمه‌ها را بزنید)؛ خروجی با پسوند .enc فقط روی پلیر باز می‌شود."
                           : "فایل‌های .enc را بکشید و رها کنید؛ خروجی ویدیوی معمولی است که روی هر پلیری پخش می‌شود.",
                AutoSize = true, Font = new Font("Tahoma", 10f, FontStyle.Bold), Margin = new Padding(3, 3, 3, 8)
            });

            _key.Width = 420; _key.RightToLeft = RightToLeft.No; _key.UseSystemPasswordChar = true;
            _show.Text = "نمایش"; _show.AutoSize = true;
            _show.CheckedChanged += (s, e) => _key.UseSystemPasswordChar = !_show.Checked;
            var row1 = Row(new Label { Text = "لایسنس (License Key):", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _key, _show);
            _key.TextChanged += (s, e) => _masterKey = null;   // another license => fetch the key again
            row1.Controls.Add(Btn("ورود و دریافت کلید", async () => { await EnsureKeyAsync(); }));
            top.Controls.Add(row1);

            if (!enc)
            {
                _legacyKey.Width = 200; _legacyKey.RightToLeft = RightToLeft.No; _legacyKey.UseSystemPasswordChar = true;
                top.Controls.Add(Row(new Label { Text = "کد قدیمی (فقط اگر فایل .enc نسخه‌ی قبلی دارید – همان کد فعال‌سازی ۸ حرفی):", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _legacyKey));
            }
            else
            {
                _product.Width = 160; _product.RightToLeft = RightToLeft.No;
                top.Controls.Add(Row(new Label { Text = "شناسه محصول/دوره (اختیاری، در هدر فایل ذخیره می‌شود):", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _product));
            }

            _out.Width = 420; _out.RightToLeft = RightToLeft.No;
            top.Controls.Add(Row(new Label { Text = "پوشه‌ی خروجی:", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _out,
                Btn("انتخاب…", BrowseOut), new Label { Text = "(خالی = کنار فایل اصلی)", AutoSize = true, Margin = new Padding(3, 6, 3, 3) }));

            _remember.Text = "به‌خاطر سپردن لایسنس (رمز شده با حساب ویندوز)"; _remember.AutoSize = true;
            var opts = Row(_remember);
            if (enc) { _verify.Text = "تأیید خودکار بعد از رمزنگاری (کندتر ولی مطمئن)"; _verify.Checked = true; _verify.AutoSize = true; opts.Controls.Add(_verify); }
            _overwrite.Text = "جایگزینی فایل هم‌نام (در غیر این صورت شماره می‌خورد)"; _overwrite.AutoSize = true; opts.Controls.Add(_overwrite);
            top.Controls.Add(opts);

            top.Controls.Add(Row(Btn("افزودن فایل…", AddFiles), Btn("افزودن پوشه…", AddFolder), Btn("حذف انتخاب‌شده‌ها", RemoveSelected), Btn("پاک کردن لیست", () => _list.Items.Clear())));
            root.Controls.Add(top, 0, 0);

            // ---------------- middle: list ----------------
            _list.Dock = DockStyle.Fill; _list.View = View.Details; _list.FullRowSelect = true; _list.GridLines = true;
            _list.RightToLeft = RightToLeft.No; _list.HideSelection = false;
            _list.Columns.Add("فایل", 520); _list.Columns.Add("حجم", 90, HorizontalAlignment.Right); _list.Columns.Add("وضعیت", 220);
            _list.AllowDrop = true;
            _list.DragEnter += (s, e) => { if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            _list.DragDrop += (s, e) => { if (!_busy) AddPaths((string[])e.Data.GetData(DataFormats.FileDrop)); };
            _list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && !_busy) RemoveSelected(); };
            root.Controls.Add(_list, 0, 1);

            // ---------------- bottom: progress + log ----------------
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 4 };
            _bar.Dock = DockStyle.Top; _bar.Height = 22; _bar.Maximum = 1000;
            _status.AutoSize = true; _status.Text = "آماده"; _status.Margin = new Padding(3, 6, 3, 6);
            _start.Text = enc ? "شروع رمزنگاری" : "شروع رمزگشایی"; _start.Width = 160; _start.Height = 34; _start.Click += (s, e) => StartRun();
            _cancel.Text = "توقف"; _cancel.Width = 100; _cancel.Height = 34; _cancel.Enabled = false; _cancel.Click += (s, e) => { if (_cts != null) _cts.Cancel(); };
            var btns = Row(_start, _cancel);
            _log.Multiline = true; _log.ReadOnly = true; _log.ScrollBars = ScrollBars.Vertical; _log.Height = 130; _log.Dock = DockStyle.Top; _log.RightToLeft = RightToLeft.No;
            bottom.Controls.Add(_bar, 0, 0); bottom.Controls.Add(_status, 0, 1); bottom.Controls.Add(btns, 0, 2); bottom.Controls.Add(_log, 0, 3);
            root.Controls.Add(bottom, 0, 2);
            Controls.Add(root);

            _lockWhileBusy.AddRange(new Control[] { _key, _legacyKey, _product, _out, _show, _remember, _verify, _overwrite });

            // load saved values
            _out.Text = _cfg.OutputDir ?? "";
            _product.Text = _cfg.ProductId ?? "";
            string k = ToolSettings.Unprotect(_cfg.RememberedLicenseProtected);
            if (k.Length > 0) { _key.Text = k; _remember.Checked = true; }
            _legacyKey.Text = ToolSettings.Unprotect(_cfg.RememberedLegacyKeyProtected);
            FormClosing += (s, e) =>
            {
                if (_busy && MessageBox.Show(this, "عملیات در حال انجام است. خارج شوید؟", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != DialogResult.Yes)
                { e.Cancel = true; return; }
                if (_cts != null) _cts.Cancel();
                SaveSettings();
            };
        }

        // ---------------------------------------------------------------- small UI helpers
        private static FlowLayoutPanel Row(params Control[] c)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 2) };
            f.Controls.AddRange(c);
            return f;
        }

        private Button Btn(string text, Action a)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 28, Padding = new Padding(6, 0, 6, 0) };
            b.Click += (s, e) => a();
            _lockWhileBusy.Add(b);
            return b;
        }

        private void Log(string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), msg); return; }
            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + msg + Environment.NewLine);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            foreach (Control c in _lockWhileBusy) c.Enabled = !busy;
            _start.Enabled = !busy; _cancel.Enabled = busy;
        }

        private void SaveSettings()
        {
            _cfg.OutputDir = _out.Text.Trim();
            _cfg.ProductId = _product.Text.Trim();
            _cfg.RememberedLicenseProtected = _remember.Checked ? ToolSettings.Protect(_key.Text) : "";
            _cfg.RememberedLegacyKeyProtected = _remember.Checked ? ToolSettings.Protect(_legacyKey.Text) : "";
            _cfg.Save();
        }

        private void Info(string text, MessageBoxIcon icon = MessageBoxIcon.Information)
        {
            MessageBox.Show(this, text, Text, MessageBoxButtons.OK, icon, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        // ---------------------------------------------------------------- key buttons
        /// <summary>Logs in with the license and keeps the master key in memory only. Returns false (after telling the user why) on failure.</summary>
        private async Task<bool> EnsureKeyAsync()
        {
            if (_masterKey != null) return true;
            string lic = _key.Text.Trim();
            if (lic.Length == 0) { Info("لایسنس را وارد کنید.", MessageBoxIcon.Warning); return false; }
            bool was = _busy;
            SetBusy(true); _status.Text = "در حال اتصال به سرور…";
            try
            {
                _masterKey = await KeyFetcher.FetchAsync(lic, _product.Text);
                Log("ورود موفق؛ کلید از سرور دریافت شد.");
                _status.Text = "کلید دریافت شد";
                return true;
            }
            catch (KeyMissingException ex)
            {
                _status.Text = "کلید روی سرور نیست";
                if (_mode == ToolMode.Encrypt)
                {
                    string nk = LavinEnc.GenerateMasterKey();
                    try { Clipboard.SetText(nk); } catch { }
                    Info(ex.Message + "\n\nیک کلید جدید ساخته و کپی شد:\n" + nk +
                         "\n\nدر پنل: اپلیکیشن‌ها ← App شما ← متغیرها (Vars) ← نام: " + AuthConfig.KeyVarName +
                         " ، مقدار: همین کلید ، گزینه‌ی auth_only روشن. ذخیره کنید، یک نسخه‌ی پشتیبان نگه دارید و دوباره «شروع» بزنید.", MessageBoxIcon.Information);
                }
                else Info(ex.Message, MessageBoxIcon.Error);
                return false;
            }
            catch (Exception ex) { _status.Text = "خطا"; Info("ورود/دریافت کلید ناموفق بود:\n" + ex.Message, MessageBoxIcon.Error); return false; }
            finally { SetBusy(was); }
        }

        private void BrowseOut()
        {
            using (var d = new FolderBrowserDialog { Description = "پوشه‌ی خروجی" })
                if (d.ShowDialog(this) == DialogResult.OK) _out.Text = d.SelectedPath;
        }

        // ---------------------------------------------------------------- list handling
        private bool Accept(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return _mode == ToolMode.Decrypt ? ext == ".enc" : (ext != ".enc" && ext != ".tmp");
        }

        private void AddPaths(IEnumerable<string> paths)
        {
            int added = 0;
            var existing = new HashSet<string>(_list.Items.Cast<ListViewItem>().Select(i => (string)i.Tag), StringComparer.OrdinalIgnoreCase);
            foreach (string p in paths)
            {
                IEnumerable<string> files;
                if (Directory.Exists(p))
                {
                    try { files = Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).ToList(); } catch { continue; }
                    if (_mode == ToolMode.Encrypt) files = files.Where(f => VideoExt.Contains(Path.GetExtension(f).ToLowerInvariant()));
                }
                else files = new[] { p };

                foreach (string f in files)
                {
                    if (!File.Exists(f) || !Accept(f) || !existing.Add(f)) continue;
                    long len = 0; try { len = new FileInfo(f).Length; } catch { }
                    var it = new ListViewItem(f) { Tag = f };
                    it.SubItems.Add(FormatSize(len)); it.SubItems.Add("در صف");
                    _list.Items.Add(it); added++;
                }
            }
            Log(added + " فایل به لیست اضافه شد.");
        }

        private void AddFiles()
        {
            using (var d = new OpenFileDialog { Multiselect = true, Title = "انتخاب فایل" })
            {
                d.Filter = _mode == ToolMode.Decrypt ? "Encrypted (*.enc)|*.enc"
                    : "Video|" + string.Join(";", VideoExt.Select(x => "*" + x)) + "|All files|*.*";
                if (d.ShowDialog(this) == DialogResult.OK) AddPaths(d.FileNames);
            }
        }

        private void AddFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "پوشه‌ی دارای فایل (زیرپوشه‌ها هم بررسی می‌شوند)" })
                if (d.ShowDialog(this) == DialogResult.OK) AddPaths(new[] { d.SelectedPath });
        }

        private void RemoveSelected()
        {
            foreach (ListViewItem i in _list.SelectedItems.Cast<ListViewItem>().ToList()) _list.Items.Remove(i);
        }

        private static string FormatSize(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
        }

        // ---------------------------------------------------------------- run
        private async void StartRun()
        {
            if (_list.Items.Count == 0) { Info("لیست خالی است.", MessageBoxIcon.Warning); return; }
            string legacy = _legacyKey.Text.Trim(), product = _product.Text.Trim(), outDir = _out.Text.Trim();
            bool enc = _mode == ToolMode.Encrypt;
            if (!await EnsureKeyAsync()) return;
            string key = _masterKey;
            if (enc && key.Length < LavinEnc.MinKeyLength) { Info("کلید روی سرور کوتاه‌تر از " + LavinEnc.MinKeyLength + " کاراکتر است؛ کلید جدید بسازید.", MessageBoxIcon.Warning); return; }
            if (outDir.Length > 0) { try { Directory.CreateDirectory(outDir); } catch (Exception ex) { Info("پوشه‌ی خروجی نامعتبر است:\n" + ex.Message, MessageBoxIcon.Error); return; } }

            SaveSettings();
            bool verify = _verify.Checked, overwrite = _overwrite.Checked;
            var items = _list.Items.Cast<ListViewItem>().ToList();
            foreach (var it in items) it.SubItems[2].Text = "در صف";
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            SetBusy(true);
            int ok = 0, fail = 0;
            DateTime t0 = DateTime.Now;

            for (int n = 0; n < items.Count; n++)
            {
                if (ct.IsCancellationRequested) break;
                ListViewItem it = items[n];
                string src = (string)it.Tag;
                int index = n;
                it.SubItems[2].Text = "در حال انجام…";
                it.EnsureVisible();
                _status.Text = "(" + (n + 1) + "/" + items.Count + ")  " + Path.GetFileName(src);
                Action<long, long> prog = (done, total) =>
                {
                    double frac = total == 0 ? 1 : (double)done / total;
                    BeginInvoke(new Action(() => _bar.Value = (int)Math.Min(1000, ((index + frac) / items.Count) * 1000)));
                };
                try
                {
                    string result = await Task.Run(() =>
                    {
                        if (enc) return Jobs.EncryptFile(src, outDir, key, product, verify, overwrite, prog, ct);
                        string fmt;
                        return Jobs.DecryptFile(src, outDir, key, legacy, overwrite, prog, ct, out fmt);
                    });
                    it.SubItems[2].Text = "✔ " + Path.GetFileName(result);
                    Log("OK   " + src + "  →  " + result);
                    ok++;
                }
                catch (OperationCanceledException) { it.SubItems[2].Text = "لغو شد"; Log("لغو شد: " + src); break; }
                catch (LavinKeyException ex) { it.SubItems[2].Text = "✘ کلید نادرست"; Log("FAIL " + src + " — " + ex.Message); fail++; }
                catch (Exception ex) { it.SubItems[2].Text = "✘ " + ex.Message; Log("FAIL " + src + " — " + ex.Message); fail++; }
            }

            _bar.Value = ct.IsCancellationRequested ? _bar.Value : _bar.Maximum;
            _status.Text = "پایان — موفق: " + ok + "  ناموفق: " + fail + "  (" + (DateTime.Now - t0).ToString(@"mm\:ss") + ")";
            Log(_status.Text);
            SetBusy(false);
        }
    }
}
