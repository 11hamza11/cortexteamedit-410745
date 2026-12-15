using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CortXWinApp {
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class BridgeHost {
        private readonly MainForm _form;
        public BridgeHost(MainForm f) { _form = f; }
        public string getDeviceCode() => CryptoVault.GetDeviceCode();
        public void copyDeviceCode() { _form.Invoke(new Action(() => Clipboard.SetText(CryptoVault.GetDeviceCode()))); }
        public string pasteClipboard() { string t = ""; _form.Invoke(new Action(() => { if (Clipboard.ContainsText()) t = Clipboard.GetText(); })); return t; }
        public void openTelegram() {
            string msg = Uri.EscapeDataString("مرحباً، أرغب بتفعيل تطبيق Cortex Team Editor— V304\nكود جهازي: " + CryptoVault.GetDeviceCode());
            _form.OpenExternal("https://t.me/CortX_Team?text=" + msg);
        }
        public void openInChrome(string url) { _form.OpenExternal(url); }
        public void openActivation() { _form.Invoke(new Action(() => _form.LoadLockScreen())); }
        public void openTrial() {
            _form.Invoke(new Action(() => {
                if (false && CryptoVault.CheckBuiltInTrialAllowed()) _form.LoadTrialScreen();
                else MessageBox.Show("انتهت مدة النسخة التجريبية — يرجى التفعيل للمتابعة.", "Cortex Team Editor— V304", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }));
        }
        public long getRemainingDays() => _form.RemainingDays;
        public void notify(string title, string body) { _form.ShowCustomToast(title, body, "standard", "#f2b60f"); }
        public void notifyRich(string title, string body, string style, string colorHex) { _form.ShowCustomToast(title, body, style, colorHex); }
        public void notifyById(string id) { _form.ShowToastById(id); }
        public string saveBase64File(string filename, string mime, string b64) {
            try {
                string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                Directory.CreateDirectory(dl);
                string safe = Path.GetFileName(string.IsNullOrWhiteSpace(filename) ? "download.bin" : filename);
                foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
                if (string.IsNullOrWhiteSpace(safe)) safe = "download.bin";
                File.WriteAllBytes(Path.Combine(dl, safe), Convert.FromBase64String(b64));
                return "OK";
            } catch (Exception ex) { return "ERR:" + ex.Message; }
        }
        public void printPage() { _form.Invoke(new Action(() => { try { _form.PrintCurrentPage(); } catch {} })); }
        public void printPageWithTitle(string customTitle) { _form.Invoke(new Action(() => { try { _form.PrintCurrentPage(); } catch {} })); }
        public string activate(string code) => _form.TryActivate(code);
    }

    public class MainForm : Form {
        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        private WebView2 _web;
        private Panel _splash;
        private int _failedAttempts = 0;
        private DateTime _lockUntil = DateTime.MinValue;
        public long RemainingDays { get; private set; } = -1;
        private readonly string _licPath;
        private readonly string _webDataDir;
        private readonly Dictionary<string, byte[]> _vfsMap = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private string _vfsEntry = "index.html";
        private int _navSeq = 0;

        public MainForm() {
            string appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CortXApps");
            Directory.CreateDirectory(appDir);
            _licPath = Path.Combine(appDir, "cortexteamedit_cx_lic.dat");
            _webDataDir = Path.Combine(appDir, "cortexteamedit_WebData");
            Directory.CreateDirectory(_webDataDir);

            Text = "Cortex Team Editor— V304";
            Width = 1120; Height = 740;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ColorTranslator.FromHtml("#0b1120");
            try { using (var ms = new MemoryStream(CryptoVault.ReadEmbedded("app.ico"))) Icon = new Icon(ms); } catch {}
            _web = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(_web);

            if (true) {
                _splash = new Panel { Dock = DockStyle.Fill, BackColor = ColorTranslator.FromHtml("#0b1120") };
                var lbl = new Label {
                    Text = "Cortex Team Editor— V304" + Environment.NewLine + Environment.NewLine + "@CortX_Team",
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 22, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Fill
                };
                _splash.Controls.Add(lbl);
                Controls.Add(_splash);
                _splash.BringToFront();
            }

            Load += async (_, __) => await InitAsync();
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            if (false) {
                try { SetWindowDisplayAffinity(this.Handle, WDA_EXCLUDEFROMCAPTURE); } catch {}
            }
        }

        private async Task InitAsync() {
          try {
            var envOpts = new CoreWebView2EnvironmentOptions("--font-render-hinting=none --disable-font-subpixel-positioning");
            var env = await CoreWebView2Environment.CreateAsync(null, _webDataDir, envOpts);
            await _web.EnsureCoreWebView2Async(env);
            _web.ZoomFactor = 1.0;
            _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.Settings.IsZoomControlEnabled = true;
            _web.CoreWebView2.Settings.IsPinchZoomEnabled = true;
            _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _web.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = true;
            _web.CoreWebView2.DownloadStarting += (s, args) => {
                try {
                    string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    Directory.CreateDirectory(dl);
                    string fn = Path.GetFileName(args.ResultFilePath ?? "export.html");
                    args.ResultFilePath = Path.Combine(dl, fn);
                    args.Handled = false;
                } catch {}
            };
            _web.CoreWebView2.NewWindowRequested += (s, args) => {
                try {
                    string uri = args.Uri ?? "";
                    if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
                        if (!uri.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) {
                            args.Handled = true;
                            OpenExternal(uri);
                        }
                    }
                } catch {}
            };
            _web.CoreWebView2.AddWebResourceRequestedFilter("https://app.local/*", CoreWebView2WebResourceContext.All);
            _web.CoreWebView2.WebResourceRequested += (s, args) => {
                if (args.Request.Uri.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) {
                    try {
                        var u = new Uri(args.Request.Uri);
                        string rel = Uri.UnescapeDataString(u.AbsolutePath ?? "").TrimStart('/');
                        if (string.IsNullOrEmpty(rel)) rel = _vfsEntry;
                        byte[] data;
                        lock (_vfsMap) {
                            if (!_vfsMap.TryGetValue(rel, out data) && rel.EndsWith("/")) _vfsMap.TryGetValue(rel + "index.html", out data);
                        }
                        if (data != null) {
                            string mime = GuessMime(rel);
                            string ct = (mime.StartsWith("text/") || mime.Contains("javascript") || mime.Contains("json") || mime.Contains("svg"))
                                ? ("Content-Type: " + mime + "; charset=utf-8")
                                : ("Content-Type: " + mime);
                            string hdr = ct + "\r\nAccept-Ranges: bytes\r\nContent-Length: " + data.Length;
                            args.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(new MemoryStream(data), 200, "OK", hdr);
                        }
                    } catch {}
                }
            };
            _web.CoreWebView2.AddHostObjectToScript("cxHost", new BridgeHost(this));
            await _web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.VaultBridge = window.chrome.webview.hostObjects.sync.cxHost; window.AndroidBridge = window.VaultBridge;" +
                "(function(){try{var s=document.createElement('style');s.id='cx-win-parity';s.textContent=" +
                "'html,body{-webkit-print-color-adjust:exact!important;print-color-adjust:exact!important;text-rendering:geometricPrecision;}" +
                "::-webkit-scrollbar{width:6px;height:6px;}::-webkit-scrollbar-thumb{background:rgba(180,140,45,0.45);border-radius:6px;}::-webkit-scrollbar-track{background:transparent;}';" +
                "if(document.head){document.head.appendChild(s);}else{document.addEventListener('DOMContentLoaded',function(){if(document.head&&!document.getElementById('cx-win-parity'))document.head.appendChild(s);});}}catch(e){}})();");

            if (true) {
                if (File.Exists(_licPath)) {
                    try {
                        long rem;
                        byte[] payload = CryptoVault.VerifyAndDecryptPaidBytes(File.ReadAllText(_licPath), out rem);
                        RemainingDays = rem;
                        LoadPayloadBytes(payload);
                    } catch {
                        try { File.Delete(_licPath); } catch {}
                        LoadLockScreen();
                    }
                } else if (false && CryptoVault.CheckBuiltInTrialAllowed()) {
                    LoadTrialScreen();
                } else {
                    LoadLockScreen();
                }
            } else {
                LoadPayloadBytes(CryptoVault.DecryptBundledBytes("m_09e722.bin"));
            }

            if (_splash != null) {
                await Task.Delay(2000);
                Controls.Remove(_splash);
                _splash.Dispose();
                _splash = null;
            }
            ShowOnceToast("welcome_sent", "أهلاً بك في فريق Cortex ♥️", "تم تثبيت التطبيق بنجاح — موفق بتجربتك معنا بالفريق ♥️", "bigtext", "#f2b60f");

          } catch (Exception initEx) {
            MessageBox.Show("تعذر تشغيل محرك العرض (Microsoft Edge WebView2 Runtime).\nيرجى تثبيت WebView2 Runtime من مايكروسوفت ثم إعادة تشغيل التطبيق.\n\n" + initEx.Message, "Cortex Team Editor— V304", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            try { OpenExternal("https://developer.microsoft.com/en-us/microsoft-edge/webview2/"); } catch {}
          }
        }

        private static string GuessMime(string path) {
            string p = (path ?? "").ToLowerInvariant();
            if (p.EndsWith(".html") || p.EndsWith(".htm")) return "text/html";
            if (p.EndsWith(".css")) return "text/css";
            if (p.EndsWith(".js") || p.EndsWith(".mjs")) return "application/javascript";
            if (p.EndsWith(".json")) return "application/json";
            if (p.EndsWith(".png")) return "image/png";
            if (p.EndsWith(".jpg") || p.EndsWith(".jpeg")) return "image/jpeg";
            if (p.EndsWith(".gif")) return "image/gif";
            if (p.EndsWith(".webp")) return "image/webp";
            if (p.EndsWith(".svg")) return "image/svg+xml";
            if (p.EndsWith(".ico")) return "image/x-icon";
            if (p.EndsWith(".mp3")) return "audio/mpeg";
            if (p.EndsWith(".wav")) return "audio/wav";
            if (p.EndsWith(".ogg")) return "audio/ogg";
            if (p.EndsWith(".m4a")) return "audio/mp4";
            if (p.EndsWith(".mp4")) return "video/mp4";
            if (p.EndsWith(".webm")) return "video/webm";
            if (p.EndsWith(".woff2")) return "font/woff2";
            if (p.EndsWith(".woff")) return "font/woff";
            if (p.EndsWith(".ttf")) return "font/ttf";
            if (p.EndsWith(".otf")) return "font/otf";
            if (p.EndsWith(".wasm")) return "application/wasm";
            if (p.EndsWith(".avif")) return "image/avif";
            if (p.EndsWith(".glb")) return "model/gltf-binary";
            if (p.EndsWith(".gltf")) return "model/gltf+json";
            if (p.EndsWith(".pdf")) return "application/pdf";
            if (p.EndsWith(".txt") || p.EndsWith(".xml")) return "text/plain";
            return "application/octet-stream";
        }

        private void LoadPayloadBytes(byte[] raw) {
            lock (_vfsMap) {
                _vfsMap.Clear();
                _vfsEntry = "index.html";
                if (raw != null && raw.Length >= 10 && raw[0] == 0x43 && raw[1] == 0x58 && raw[2] == 0x56 && raw[3] == 0x31) {
                    int pos = 4;
                    int eLen = (raw[pos] << 8) | raw[pos + 1]; pos += 2;
                    _vfsEntry = Encoding.UTF8.GetString(raw, pos, eLen); pos += eLen;
                    int count = (raw[pos] << 24) | (raw[pos + 1] << 16) | (raw[pos + 2] << 8) | raw[pos + 3]; pos += 4;
                    for (int i = 0; i < count && pos + 2 <= raw.Length; i++) {
                        int pLen = (raw[pos] << 8) | raw[pos + 1]; pos += 2;
                        string rel = Encoding.UTF8.GetString(raw, pos, pLen); pos += pLen;
                        int dLen = (raw[pos] << 24) | (raw[pos + 1] << 16) | (raw[pos + 2] << 8) | raw[pos + 3]; pos += 4;
                        int take = Math.Min(dLen, Math.Max(0, raw.Length - pos));
                        byte[] data = new byte[take];
                        Buffer.BlockCopy(raw, pos, data, 0, take);
                        pos += dLen;
                        _vfsMap[rel] = data;
                    }
                    Array.Clear(raw, 0, raw.Length);
                } else {
                    _vfsMap["index.html"] = raw ?? new byte[0];
                }
            }
            _navSeq++;
            _web.CoreWebView2.Navigate("https://app.local/" + _vfsEntry + "?v=" + _navSeq);
        }

        private int _activeToastSlots = 0;

        public void ShowToastById(string id) {
            if (id == "welcome_vip") { ShowCustomToast("🛡️ مرحباً بك في نسختك الأصلية", "كل الميزات مفعّلة بالكامل وتعمل أوفلاين 100%", "bigtext", "#10b981"); return; }
            if (id == "daily_plan") { ShowCustomToast("📋 خطة اليوم السريعة", "راجع الدرس الأول | أكمل الاختبار القصير | احفظ تقدمك", "inbox", "#6366f1"); return; }
        }

        public void ShowOnceToast(string key, string title, string body, string style, string colorHex) {
            try {
                string safeKey = string.Concat((key ?? "k").Split(Path.GetInvalidFileNameChars()));
                string flagPath = Path.Combine(Path.GetDirectoryName(_licPath), "cortexteamedit_" + safeKey + ".flag");
                if (!File.Exists(flagPath)) {
                    try { File.WriteAllText(flagPath, "1"); } catch {}
                    ShowCustomToast(title, body, style, colorHex);
                }
            } catch {}
        }

        public void ShowCustomToast(string title, string body, string style, string colorHex) {
            Invoke(new Action(() => {
                try {
                    if ("default" != "silent") {
                        if ("default" == "alarm") System.Media.SystemSounds.Exclamation.Play();
                        else if ("default" == "ringtone") System.Media.SystemSounds.Hand.Play();
                        else System.Media.SystemSounds.Asterisk.Play();
                    }
                    Color accent = ColorTranslator.FromHtml((colorHex != null && colorHex.StartsWith("#")) ? colorHex : "#f2b60f");
                    string formattedBody = (style == "inbox" && body != null) ? ("• " + body.Replace("|", Environment.NewLine + "• ")) : (body ?? "");
                    var toast = new Form {
                        FormBorderStyle = FormBorderStyle.None,
                        StartPosition = FormStartPosition.Manual,
                        ShowInTaskbar = false,
                        TopMost = true,
                        Width = 360,
                        Height = (style == "bigtext" || style == "inbox") ? 136 : 96,
                        BackColor = Color.FromArgb(15, 23, 42)
                    };
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    int slot = _activeToastSlots++;
                    int yPos = Math.Max(wa.Top + 18, wa.Bottom - toast.Height - 18 - (slot * 148));
                    toast.Location = new Point(wa.Right - toast.Width - 18, yPos);
                    var stripe = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = accent };
                    toast.Controls.Add(stripe);
                    try {
                        using (var ms = new MemoryStream(CryptoVault.ReadEmbedded("p_e8c244.dat")))
                        using (var tmpImg = Image.FromStream(ms)) {
                            var pic = new PictureBox { Image = new Bitmap(tmpImg), SizeMode = PictureBoxSizeMode.Zoom, Width = 44, Height = 44, Location = new Point(toast.Width - 62, 16) };
                            toast.Controls.Add(pic);
                        }
                    } catch {}
                    var lblT = new Label {
                        Text = title ?? "",
                        ForeColor = Color.White,
                        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                        Location = new Point(14, 12),
                        Width = toast.Width - 84,
                        Height = 24,
                        RightToLeft = RightToLeft.Yes
                    };
                    var lblB = new Label {
                        Text = formattedBody,
                        ForeColor = Color.FromArgb(203, 213, 225),
                        Font = new Font("Segoe UI", 9f),
                        Location = new Point(14, 38),
                        Width = toast.Width - 84,
                        Height = toast.Height - 48,
                        RightToLeft = RightToLeft.Yes
                    };
                    toast.Controls.Add(lblT);
                    toast.Controls.Add(lblB);
                    toast.Click += (_, __) => toast.Close();
                    lblT.Click += (_, __) => toast.Close();
                    lblB.Click += (_, __) => toast.Close();
                    var tmr = new System.Windows.Forms.Timer { Interval = 6000 };
                    tmr.Tick += (_, __) => { tmr.Stop(); try { toast.Close(); } catch {} };
                    toast.FormClosed += (_, __) => { _activeToastSlots = Math.Max(0, _activeToastSlots - 1); try { tmr.Stop(); tmr.Dispose(); } catch {} };
                    tmr.Start();
                    toast.Show();
                } catch {}
            }));
        }

        public void LoadLockScreen() { LoadPayloadBytes(CryptoVault.DecryptBundledBytes("k_d19e69.dat")); }
        public void LoadTrialScreen() { LoadPayloadBytes(CryptoVault.DecryptBundledBytes("t_8d2fd8.idx")); }
        public void PrintCurrentPage() { try { if (_web != null && _web.CoreWebView2 != null) _web.CoreWebView2.ShowPrintUI(); } catch {} }
        public void OpenExternal(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch {} }

        public string TryActivate(string code) {
            if (DateTime.Now < _lockUntil) return "محاولات كثيرة خاطئة — انتظر 30 ثانية.";
            try {
                long rem;
                byte[] payload = CryptoVault.VerifyAndDecryptPaidBytes(code, out rem);
                _failedAttempts = 0;
                RemainingDays = rem;
                File.WriteAllText(_licPath, code.Trim());
                Invoke(new Action(() => LoadPayloadBytes(payload)));
                return "OK";
            } catch (Exception ex) {
                _failedAttempts++;
                if (_failedAttempts >= 5) { _lockUntil = DateTime.Now.AddSeconds(30); _failedAttempts = 0; }
                return ex.Message;
            }
        }
    }
}
