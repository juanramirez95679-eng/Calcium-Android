using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Quorum = QuorumAPI.QuorumAPI;

namespace CalciumDesktop
{
    internal static class Program
    {
        // Every embedded UI asset the HUD needs. Kept in sync with build.ps1's
        // /resource: flags so adding a new file is one place.
        private static readonly string[] UI_ASSETS = {
            "calcium-executor.html", "styles.css", "calcium.js",
            "calcium-logo.png", "calcium.ico", "favicon.ico",
        };

        // Try to drop one embedded asset into `dir`. Returns true if the file
        // ends up on disk there (whether we just wrote it or it was already present).
        private static bool TryExtractEmbedded(string dir, string name)
        {
            try
            {
                string outPath = Path.Combine(dir, name);
                if (File.Exists(outPath) && new FileInfo(outPath).Length > 0) return true;
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return File.Exists(outPath);
                    Directory.CreateDirectory(dir);
                    string tmp = outPath + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    using (var fs = File.Create(tmp)) s.CopyTo(fs);
                    try { if (File.Exists(outPath)) File.Delete(outPath); } catch { }
                    File.Move(tmp, outPath);
                    return true;
                }
            }
            catch { return false; }
        }

        // Find a usable folder we can write all UI assets into. Tries the exe's own
        // folder first (quickest), then %LOCALAPPDATA%\Calcium\ui, then %TEMP%\Calcium\ui.
        // Protects against Program Files / SmartScreen / Defender write refusals that
        // caused the "html missing" popup for some users.
        private static string ResolveAssetDir(string baseDir)
        {
            var candidates = new List<string> {
                baseDir,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Calcium", "ui"),
                Path.Combine(Path.GetTempPath(), "Calcium", "ui"),
            };
            foreach (var dir in candidates) {
                try {
                    Directory.CreateDirectory(dir);
                    // Write-probe: if we can drop the html here, the dir sticks.
                    if (TryExtractEmbedded(dir, "calcium-executor.html")) {
                        foreach (var a in UI_ASSETS) TryExtractEmbedded(dir, a);
                        if (File.Exists(Path.Combine(dir, "calcium-executor.html"))) return dir;
                    }
                } catch { }
            }
            return null;
        }

        [STAThread]
        private static void Main()
        {
            // Visible crash reporter — writes %TEMP%\calcium-crash.log AND pops
            // a MessageBox on any unhandled exception so silent-death is impossible.
            var logPath = Path.Combine(Path.GetTempPath(), "calcium-crash.log");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportCrash(logPath, e.ExceptionObject as Exception, "AppDomain");
            Application.ThreadException += (s, e) => ReportCrash(logPath, e.Exception, "WinForms");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            try
            {
                File.AppendAllText(logPath, "[" + DateTime.Now.ToString("HH:mm:ss") + "] boot start\r\n");
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                try { Directory.SetCurrentDirectory(baseDir); } catch { }

                string assetDir = ResolveAssetDir(baseDir);
                if (assetDir == null) {
                    MessageBox.Show(
                        "Calcium couldn't write its UI files to any of these locations:\n\n" +
                        "  • " + baseDir + "\n" +
                        "  • " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Calcium", "ui") + "\n" +
                        "  • " + Path.Combine(Path.GetTempPath(), "Calcium", "ui") + "\n\n" +
                        "Usually your antivirus blocked it. Add an exclusion for the Calcium folder or run as administrator.",
                        "Calcium", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // Up-front WebView2 Runtime check: if Evergreen isn't installed,
                // CoreWebView2Environment.CreateAsync fails with a cryptic error.
                // Detect, offer an auto-install (uses the MicrosoftEdgeWebView2Setup.exe
                // bootstrapper from microsoft.com/en-us/edge/webview2/).
                if (!WebView2RuntimeInstalled())
                {
                    var r = MessageBox.Show(
                        "Calcium needs the Microsoft WebView2 Runtime (a free Microsoft component).\n\n" +
                        "Click Yes to open the download page in your browser, install it, then relaunch Calcium.",
                        "Calcium", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (r == DialogResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true }); } catch { }
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new CalciumForm(assetDir));
                File.AppendAllText(logPath, "[" + DateTime.Now.ToString("HH:mm:ss") + "] clean exit\r\n");
            }
            catch (Exception ex) { ReportCrash(logPath, ex, "Main"); }
        }

        static void ReportCrash(string logPath, Exception ex, string site)
        {
            try {
                var msg = "[" + DateTime.Now.ToString("HH:mm:ss") + "] CRASH in " + site + "\r\n" + ex + "\r\n\r\n";
                File.AppendAllText(logPath, msg);
                MessageBox.Show(
                    "Calcium crashed:\n\n" + (ex == null ? "(null)" : ex.Message) +
                    "\n\nFull trace: " + logPath,
                    "Calcium — error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            } catch { }
        }

        static bool WebView2RuntimeInstalled()
        {
            try
            {
                string[] keys = {
                    @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
                    @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
                };
                foreach (var scope in new[] { Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryHive.CurrentUser })
                {
                    using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(scope, Microsoft.Win32.RegistryView.Default))
                    {
                        foreach (var k in keys)
                        {
                            using (var sub = b.OpenSubKey(k))
                            {
                                if (sub == null) continue;
                                var v = sub.GetValue("pv") as string;
                                if (!string.IsNullOrEmpty(v) && v != "0.0.0.0") return true;
                            }
                        }
                    }
                }
                return false;
            }
            catch { return true; }
        }
    }

    internal sealed class CalciumForm : Form
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 0x2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const int ResizeGrip = 6;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private readonly string _baseDir;
        private readonly string _scriptsDir;
        private readonly string _autoExecDir;
        private readonly WebView2 _webView;
        private readonly Timer _pollTimer;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly object _attachLock = new object();
        private volatile bool _isAttaching;
        private volatile bool _autoAttachEnabled;
        private volatile bool _autoExecEnabled = true;

        public CalciumForm(string baseDir)
        {
            _baseDir = baseDir;
            _scriptsDir = Path.Combine(baseDir, "scripts");
            _autoExecDir = Path.Combine(baseDir, "autoexec");
            Directory.CreateDirectory(_scriptsDir);
            Directory.CreateDirectory(_autoExecDir);

            Text = "Calcium Executor";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1160, 740);
            MinimumSize = new Size(780, 520);
            BackColor = Color.FromArgb(8, 10, 15);
            DoubleBuffered = true;
            Icon = LoadAppIcon(baseDir);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(8, 10, 15)
            };
            Controls.Add(_webView);

            _pollTimer = new Timer { Interval = 2000 };
            _pollTimer.Tick += async (_, __) => await OnPollTickAsync();

            Load += OnFormLoad;
            FormClosing += (_, __) => _pollTimer.Stop();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                Point pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
                bool left = pt.X <= ResizeGrip;
                bool right = pt.X >= ClientSize.Width - ResizeGrip;
                bool top = pt.Y <= ResizeGrip;
                bool bottom = pt.Y >= ClientSize.Height - ResizeGrip;

                if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
                return;
            }
            base.WndProc(ref m);
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            // Native bridge is optional — if bin\CalciumNative.dll is missing
            // the UI still runs, native-only features just stay disabled.
            // Previously threw a modal on every launch; now silent, logged to
            // %TEMP%\calcium-crash.log for debugging.
            try { Quorum.EnsureInitialized(); }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "calcium-crash.log"),
                    "[" + DateTime.Now.ToString("HH:mm:ss") + "] native bridge unavailable: " + ex.Message + "\r\n"); } catch {}
            }

            try
            {
                string userDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CalciumExecutor",
                    "WebView2"
                );
                Directory.CreateDirectory(userDataDir);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await _webView.EnsureCoreWebView2Async(env);

                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                _webView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "calcium.local",
                    _baseDir,
                    CoreWebView2HostResourceAccessKind.Allow
                );
                _webView.CoreWebView2.Navigate("https://calcium.local/calcium-executor.html");
                _pollTimer.Start();
                var _autoOffsets = MaybeAutoDumpOffsetsAsync(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Calcium couldn't start the in-app browser:\n\n" + ex.Message +
                    "\n\nThe Microsoft WebView2 Runtime may be missing or corrupted. " +
                    "Install (or reinstall) it from:\n\nhttps://go.microsoft.com/fwlink/p/?LinkId=2124703",
                    "Calcium", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private async void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                Dictionary<string, object> root = _json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (root == null || !root.ContainsKey("action")) return;
                string action = Convert.ToString(root["action"]) ?? "";

                switch (action)
                {
                    case "dragWindow":
                        if (WindowState == FormWindowState.Normal)
                        {
                            ReleaseCapture();
                            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
                        }
                        break;

                    case "minimize":
                        WindowState = FormWindowState.Minimized;
                        break;

                    case "maximize":
                        if (WindowState == FormWindowState.Maximized)
                        {
                            WindowState = FormWindowState.Normal;
                        }
                        else
                        {
                            MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
                            WindowState = FormWindowState.Maximized;
                        }
                        break;

                    case "topmost":
                        TopMost = GetBool(root, "enabled");
                        break;

                    case "close":
                        Close();
                        break;

                    case "attach":
                        await HandleAttachAsync();
                        break;

                    case "execute":
                        string script = GetString(root, "script");
                        int scriptLen = script != null ? script.Length : 0;
                        var execRes = await Task.Run(() =>
                        {
                            string err;
                            bool rbxOpen = IsRobloxRunning();
                            int attachBefore = 0;
                            try { attachBefore = Quorum.GetAttachState(); } catch { }
                            bool ok = Quorum.ExecuteScriptWithResult(script, out err);
                            int count = 0;
                            try { count = Quorum.GetClientsList().Count; } catch { }
                            return new { ok, err, count, rbxOpen, attachBefore };
                        });
                        if (!execRes.rbxOpen)
                        {
                            PostLog("Execute blocked: RobloxPlayerBeta is not running.", "err");
                        }
                        else if (execRes.attachBefore != 1)
                        {
                            PostLog("Execute blocked: not attached. Click Attach first.", "err");
                        }
                        else if (execRes.ok)
                        {
                            PostLog("Executed " + scriptLen + " bytes on " + execRes.count + " client(s).", "ok");
                        }
                        else
                        {
                            PostLog("Execute failed: " + (execRes.err ?? "unknown"), "err");
                        }
                        break;

                    case "setAutoAttach":
                        bool auto = GetBool(root, "enabled");
                        _autoAttachEnabled = auto;
                        await Task.Run(() =>
                        {
                            try { Quorum.SetAutoInject(auto); } catch { }
                        });
                        PostLog("Auto-Attach " + (auto ? "enabled." : "disabled."), "info");
                        break;

                    case "setAutoExec":
                        _autoExecEnabled = GetBool(root, "enabled");
                        PostLog("Auto-Execute " + (_autoExecEnabled ? "enabled." : "disabled."), "info");
                        break;

                    case "listLocalScripts":
                        PushLocalScripts();
                        break;

                    case "readLocalScript":
                        HandleReadLocalScript(GetString(root, "name"), GetBool(root, "run"));
                        break;

                    case "saveLocalScript":
                        HandleSaveLocalScript(GetString(root, "name", "script.luau"), GetString(root, "content"));
                        break;

                    case "deleteLocalScript":
                        HandleDeleteLocalScript(GetString(root, "name"));
                        break;

                    case "openFolder":
                        string which = GetString(root, "target", "scripts");
                        string folder = which == "autoexec" ? _autoExecDir : _scriptsDir;
                        Directory.CreateDirectory(folder);
                        Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
                        break;

                    case "launchRoblox":
                        Process.Start(new ProcessStartInfo("roblox://") { UseShellExecute = true });
                        PostLog("Launching Roblox client...", "info");
                        break;

                    case "killRoblox":
                        await Task.Run(() => Quorum.KillRoblox());
                        PushAttachState();
                        PostLog("Terminated RobloxPlayerBeta.", "warn");
                        break;

                    case "getAttachState":
                        PushAttachState();
                        break;

                    case "openFile":
                        HandleOpenFile();
                        break;

                    case "saveFile":
                        HandleSaveFile(GetString(root, "name", "script.luau"), GetString(root, "content"));
                        break;

                    case "fetchWeao":
                        await HandleFetchWeaoAsync();
                        break;

                    case "fetchScriptBlox":
                        await HandleFetchScriptBloxAsync(GetString(root, "requestId"), GetString(root, "url"));
                        break;

                    case "runBenchmark":
                        await HandleRunBenchmarkAsync(GetString(root, "script"));
                        break;

                    case "runDiagnostic":
                        await HandleRunDiagnosticAsync(GetString(root, "script"), GetString(root, "token"));
                        break;

                    case "getRobloxVersion":
                        HandleGetRobloxVersion();
                        break;

                    case "openWorkspaceFolder":
                        HandleOpenWorkspaceFolder();
                        break;

                    case "clearWorkspace":
                        HandleClearWorkspace();
                        break;

                    case "checkInjectorHealth":
                        HandleCheckInjectorHealth();
                        break;

                    case "dumpOffsets":
                        HandleDumpOffsets();
                        break;

                    case "restartRoblox":
                        await HandleRestartRobloxAsync();
                        break;
                }
            }
            catch (Exception ex)
            {
                PostLog("Host error: " + ex.Message, "err");
            }
        }

        private DateTime _nextAutoAttachAttempt = DateTime.MinValue;
        private string _lastSeenRobloxVersion = null;
        private DateTime _lastOffsetCheck = DateTime.MinValue;
        private DateTime _lastOffsetDump = DateTime.MinValue;

        private static bool IsRobloxRunning()
        {
            try { if (IsRobloxRunning()) return true; } catch { }
            foreach (var name in new[] { "RobloxPlayerBeta", "RobloxPlayer", "Roblox" })
            {
                try { if (Process.GetProcessesByName(name).Length > 0) return true; } catch { }
            }
            return false;
        }

        private async Task OnPollTickAsync()
        {
            try { await MaybeAutoDumpOffsetsAsync(false); } catch { }

            if (_autoAttachEnabled
                && !_isAttaching
                && IsRobloxRunning()
                && Quorum.GetAttachState() == 0
                && DateTime.UtcNow >= _nextAutoAttachAttempt)
            {
                _nextAutoAttachAttempt = DateTime.UtcNow.AddSeconds(8);
                await HandleAttachAsync();
                return;
            }
            if (!IsRobloxRunning())
            {
                _nextAutoAttachAttempt = DateTime.MinValue;
            }
            PushAttachState();
        }

        private async Task HandleAttachAsync()
        {
            if (_isAttaching) return;
            if (!IsRobloxRunning())
            {
                PostToHud(new { type = "attachState", state = "detached", robloxOpen = false, clients = new object[0] });
                PostLog("RobloxPlayerBeta is not running. Launch Roblox first.", "warn");
                return;
            }

            _isAttaching = true;
            PostToHud(new { type = "attachState", state = "attaching", robloxOpen = true });

            try
            {
                const int maxAttempts = 3;
                int result = 0;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    if (!IsRobloxRunning())
                    {
                        PostLog("Attach aborted: Roblox closed during injection.", "warn");
                        break;
                    }
                    if (attempt > 1)
                    {
                        PostLog("Retrying injection (attempt " + attempt + "/" + maxAttempts + ")...", "info");
                        await Task.Delay(750);
                    }
                    result = await Task.Run(() =>
                    {
                        lock (_attachLock)
                        {
                            try
                            {
                                if (Quorum.GetAttachState() == 1) return 1;
                                return Quorum.AttachAPIWithState();
                            }
                            catch (DllNotFoundException)
                            {
                                return -2;
                            }
                            catch (Exception)
                            {
                                return -1;
                            }
                        }
                    });
                    if (result == 1)
                    {
                        break;
                    }
                    if (result == -2)
                    {
                        PostLog("CalciumNative.dll could not be loaded from bin\\. Ensure bin\\CalciumNative.dll exists.", "err");
                        break;
                    }
                    if (result == -1)
                    {
                        PostLog("Injector threw an exception (attempt " + attempt + ").", "warn");
                    }
                    else
                    {
                        PostLog("No clients attached yet (attempt " + attempt + ").", "warn");
                    }
                }

                PushAttachState();
                if (result == 1)
                {
                    PostLog("Calcium attached.", "ok");
                    try { HandleDumpOffsets(); } catch { }
                    if (_autoExecEnabled)
                    {
                        await RunAutoExecScriptsAsync();
                    }
                }
                else if (result != -2)
                {
                    PostLog("Attach failed after " + maxAttempts + " attempts. Rejoin the game and try again.", "err");
                }
            }
            catch (Exception ex)
            {
                PushAttachState();
                PostLog("Attach error: " + ex.Message, "err");
            }
            finally
            {
                _isAttaching = false;
            }
        }

        private void PushAttachState()
        {
            bool robloxOpen = IsRobloxRunning();
            List<QuorumAPI.QuorumAPI.ClientInfo> clients = new List<QuorumAPI.QuorumAPI.ClientInfo>();
            if (robloxOpen)
            {
                try { clients = Quorum.GetClientsList(); } catch { }
            }
            var clientDtos = clients.Select(c => new { name = c.name, id = c.id, version = c.version }).ToArray();
            PostToHud(new
            {
                type = "attachState",
                state = _isAttaching ? "attaching" : (clients.Count > 0 ? "attached" : "detached"),
                robloxOpen = robloxOpen,
                clients = clientDtos
            });
        }

        private void HandleOpenFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "Luau / Lua Scripts|*.luau;*.lua;*.txt|All Files|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    PostToHud(new
                    {
                        type = "openFileResult",
                        name = Path.GetFileName(dlg.FileName),
                        content = File.ReadAllText(dlg.FileName, Encoding.UTF8)
                    });
                }
            }
        }

        private void HandleSaveFile(string defaultName, string content)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.FileName = string.IsNullOrEmpty(defaultName) ? "script.luau" : defaultName;
                dlg.Filter = "Luau Script|*.luau|Lua Script|*.lua|Text File|*.txt|All Files|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, content ?? "", Encoding.UTF8);
                    PostLog("Saved " + Path.GetFileName(dlg.FileName) + ".", "ok");
                }
            }
        }

        private async Task HandleFetchWeaoAsync()
        {
            try
            {
                string raw = await Task.Run(() =>
                {
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "WEAO-3PService");
                        return wc.DownloadString("https://weao.xyz/api/versions/current");
                    }
                });
                object parsed = _json.DeserializeObject(raw);
                PostToHud(new { type = "weaoResult", ok = true, data = parsed });
            }
            catch (Exception ex)
            {
                PostToHud(new { type = "weaoResult", ok = false, error = ex.Message });
            }
        }

        private void HandleGetRobloxVersion()
        {
            try
            {
                string versionsDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Roblox", "Versions");
                string file = null;
                string ver = null;
                if (Directory.Exists(versionsDir))
                {
                    foreach (string dir in Directory.GetDirectories(versionsDir))
                    {
                        string candidate = Path.Combine(dir, "RobloxPlayerBeta.exe");
                        if (File.Exists(candidate))
                        {
                            file = candidate;
                            try
                            {
                                var fvi = FileVersionInfo.GetVersionInfo(candidate);
                                ver = fvi.FileVersion;
                            }
                            catch { }
                            break;
                        }
                    }
                }
                PostToHud(new
                {
                    type = "robloxVersionLocal",
                    ok = file != null,
                    path = file,
                    version = ver
                });
            }
            catch (Exception ex)
            {
                PostToHud(new { type = "robloxVersionLocal", ok = false, error = ex.Message });
            }
        }

        private void HandleOpenWorkspaceFolder()
        {
            string dir = Path.Combine(_baseDir, "workspace");
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                PostLog("Could not open workspace folder: " + ex.Message, "err");
            }
        }

        private void HandleClearWorkspace()
        {
            int removed = 0;
            string[] dirs = new[]
            {
                Path.Combine(_baseDir, "workspace"),
                Path.Combine(_baseDir, "bin", "workspace"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalciumExecutor", "workspace"),
            };
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                try
                {
                    foreach (string file in Directory.GetFiles(d, "calcium_*"))
                    {
                        try { File.Delete(file); removed++; } catch { }
                    }
                }
                catch { }
            }
            PostLog("Cleared " + removed + " workspace file(s).", "ok");
        }

        private string GetLocalRobloxVersion()
        {
            try
            {
                string versionsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");
                if (!Directory.Exists(versionsDir)) return null;
                foreach (string dir in Directory.GetDirectories(versionsDir))
                {
                    string candidate = Path.Combine(dir, "RobloxPlayerBeta.exe");
                    if (File.Exists(candidate))
                    {
                        try { return FileVersionInfo.GetVersionInfo(candidate).FileVersion; } catch { return null; }
                    }
                }
            }
            catch { }
            return null;
        }

        private async Task MaybeAutoDumpOffsetsAsync(bool force = false)
        {
            try
            {
                if (!force && DateTime.UtcNow < _lastOffsetCheck.AddSeconds(30)) return;
                _lastOffsetCheck = DateTime.UtcNow;

                string ver = GetLocalRobloxVersion();
                bool versionChanged = !string.IsNullOrEmpty(ver) && !string.Equals(ver, _lastSeenRobloxVersion, StringComparison.OrdinalIgnoreCase);
                bool first = _lastSeenRobloxVersion == null && !string.IsNullOrEmpty(ver);
                if (!force && !versionChanged && !first) return;

                if (!string.IsNullOrEmpty(ver)) _lastSeenRobloxVersion = ver;

                // Auto-dump local state (never offline)
                if (force || versionChanged || (DateTime.UtcNow - _lastOffsetDump).TotalMinutes > 10)
                {
                    _lastOffsetDump = DateTime.UtcNow;
                    HandleDumpOffsets();
                    if (versionChanged) PostLog("Roblox version changed -> " + ver + ". Offsets auto-dumped.", "warn");
                    else PostLog("Offsets auto-dumped (Roblox " + (ver ?? "unknown") + ").", "info");
                }

                // Best-effort remote offsets fetch (adapts when available)
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create("https://calcium-executor.pages.dev/api/offsets");
                    req.Method = "GET";
                    req.Timeout = 8000;
                    req.UserAgent = "Calcium/1.0";
                    using (var resp = (HttpWebResponse)await req.GetResponseAsync())
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string json = await sr.ReadToEndAsync();
                        if (!string.IsNullOrWhiteSpace(json) && json.TrimStart().StartsWith("{"))
                        {
                            string outPath = Path.Combine(_baseDir, "bin", "offsets.remote.json");
                            File.WriteAllText(outPath, json, Encoding.UTF8);
                            PostLog("Remote offsets synced (calcium-executor.pages.dev).", "ok");
                        }
                    }
                }
                catch { /* offline is fine - local dump already exists */ }
            }
            catch { }
        }

        private void HandleDumpOffsets()
        {
            try
            {
                string versionsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");
                string rbxPath = null, rbxVersion = null, rbxDir = null;
                if (Directory.Exists(versionsDir))
                {
                    foreach (string dir in Directory.GetDirectories(versionsDir))
                    {
                        string candidate = Path.Combine(dir, "RobloxPlayerBeta.exe");
                        if (File.Exists(candidate))
                        {
                            rbxDir = dir; rbxPath = candidate;
                            try { rbxVersion = FileVersionInfo.GetVersionInfo(candidate).FileVersion; } catch { }
                            break;
                        }
                    }
                }

                string nativePath = Path.Combine(_baseDir, "bin", "CalciumNative.dll");
                string nativeHash = null;
                long nativeSize = 0;
                if (File.Exists(nativePath))
                {
                    var fi = new FileInfo(nativePath); nativeSize = fi.Length;
                    try {
                        using (var sha = System.Security.Cryptography.SHA256.Create())
                        using (var fs = File.OpenRead(nativePath))
                            nativeHash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                    } catch { }
                }

                bool rbxRunning = IsRobloxRunning();
                int attach = 0; string attachErr = null;
                try { attach = Quorum.GetAttachState(); } catch (Exception ex) { attachErr = ex.Message; }
                var clients = new List<object>();
                try {
                    foreach (var c in Quorum.GetClientsList())
                        clients.Add(new { name = c.name, id = c.id, version = c.version });
                } catch { }

                var report = new {
                    ok = true,
                    dumped_at_utc = DateTime.UtcNow.ToString("o"),
                    dumper = "Calcium built-in offset dumper",
                    roblox = new { running = rbxRunning, path = rbxPath, dir = rbxDir, version = rbxVersion },
                    native = new { path = nativePath, exists = File.Exists(nativePath), size = nativeSize, sha256 = nativeHash },
                    attach = new { state = attach, clients = clients, error = attachErr },
                    note = "Offsets/signatures are resolved live by CalciumNative pattern scan. This dump captures the current local Roblox build + bridge state for debugging/updating."
                };

                string json = _json.Serialize(report);
                string outDir = Path.Combine(_baseDir, "workspace");
                Directory.CreateDirectory(outDir);
                string outPath = Path.Combine(outDir, "calcium_offsets.json");
                File.WriteAllText(outPath, json, Encoding.UTF8);
                try { File.WriteAllText(Path.Combine(_baseDir, "bin", "calcium_offsets.json"), json, Encoding.UTF8); } catch { }

                PostToHud(new { type = "offsetsDumped", ok = true, path = outPath, data = report });
                PostLog("Offsets dumped -> " + outPath, "ok");
            }
            catch (Exception ex)
            {
                PostToHud(new { type = "offsetsDumped", ok = false, error = ex.Message });
                PostLog("Offset dump failed: " + ex.Message, "err");
            }
        }

        private void HandleCheckInjectorHealth()
        {
            string nativePath = Path.Combine(_baseDir, "bin", "CalciumNative.dll");
            bool nativeExists = File.Exists(nativePath);
            long nativeSize = nativeExists ? new FileInfo(nativePath).Length : 0;
            bool rbxRunning = IsRobloxRunning();
            int attach = 0;
            string attachErr = null;
            try { attach = Quorum.GetAttachState(); }
            catch (Exception ex) { attachErr = ex.Message; }
            int clientCount = 0;
            try { clientCount = Quorum.GetClientsList().Count; } catch { }
            PostToHud(new
            {
                type = "injectorHealth",
                // Key kept as "xeno" for HUD JS back-compat; value is the native bridge.
                xeno = new { exists = nativeExists, path = nativePath, size = nativeSize },
                native = new { exists = nativeExists, path = nativePath, size = nativeSize },
                robloxRunning = rbxRunning,
                attachState = attach,
                clientCount = clientCount,
                error = attachErr
            });
            PostLog("Diagnostic: Native=" + (nativeExists ? "OK" : "MISSING")
                + " | Roblox=" + (rbxRunning ? "running" : "not running")
                + " | Attach=" + (attach == 1 ? "attached" : "detached")
                + " | Clients=" + clientCount
                + (attachErr != null ? (" | err=" + attachErr) : ""),
                "info");
        }

        private async Task HandleRestartRobloxAsync()
        {
            if (IsRobloxRunning())
            {
                await Task.Run(() => Quorum.KillRoblox());
                PostLog("Terminated Roblox. Waiting to relaunch...", "warn");
                await Task.Delay(800);
            }
            try
            {
                Process.Start(new ProcessStartInfo("roblox://") { UseShellExecute = true });
                PostLog("Relaunching Roblox...", "info");
            }
            catch (Exception ex)
            {
                PostLog("Could not relaunch Roblox: " + ex.Message, "err");
            }
        }

        private async Task HandleRunDiagnosticAsync(string script, string token)
        {
            if (string.IsNullOrWhiteSpace(script) || string.IsNullOrWhiteSpace(token))
            {
                PostToHud(new { type = "diagnosticResult", ok = false, error = "Missing script or token" });
                return;
            }
            if (!Quorum.IsRobloxOpen() || Quorum.GetAttachState() != 1)
            {
                PostToHud(new { type = "diagnosticResult", ok = false, error = "Not attached - attach first" });
                return;
            }

            string[] dirs = new[]
            {
                Path.Combine(_baseDir, "workspace"),
                Path.Combine(_baseDir, "bin", "workspace"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalciumExecutor", "workspace"),
            };
            string reportName = "calcium_diag_report_" + token + ".txt";
            foreach (string d in dirs)
            {
                try { Directory.CreateDirectory(d); } catch { }
                try { string p = Path.Combine(d, reportName); if (File.Exists(p)) File.Delete(p); } catch { }
            }

            PostLog("Dispatching diagnostic (token=" + token + ")...", "info");
            var exec = await Task.Run(() =>
            {
                string err;
                bool ok = Quorum.ExecuteScriptWithResult(script, out err);
                return new { ok, err };
            });
            if (!exec.ok)
            {
                PostToHud(new { type = "diagnosticResult", ok = false, error = exec.err ?? "Execute failed" });
                return;
            }

            string payload = null;
            string foundAt = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(6);
            while (DateTime.UtcNow < deadline)
            {
                foreach (string d in dirs)
                {
                    string p = Path.Combine(d, reportName);
                    if (File.Exists(p))
                    {
                        try { payload = File.ReadAllText(p, Encoding.UTF8); foundAt = p; } catch { }
                        break;
                    }
                }
                if (payload != null) break;
                await Task.Delay(200);
            }

            if (payload == null)
            {
                PostToHud(new { type = "diagnosticResult", ok = true, lines = new string[0] });
                return;
            }

            string[] lines = payload.Replace("\r\n", "\n").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            try { File.Delete(foundAt); } catch { }
            PostToHud(new { type = "diagnosticResult", ok = true, lines = lines });
        }

        private async Task HandleRunBenchmarkAsync(string script)
        {
            if (string.IsNullOrWhiteSpace(script))
            {
                PostToHud(new { type = "benchmarkResults", ok = false, error = "Empty benchmark script" });
                return;
            }
            if (!Quorum.IsRobloxOpen() || Quorum.GetAttachState() != 1)
            {
                PostToHud(new { type = "benchmarkResults", ok = false, error = "Not attached to Roblox" });
                return;
            }

            string[] candidateDirs = new[]
            {
                Path.Combine(_baseDir, "workspace"),
                Path.Combine(_baseDir, "bin", "workspace"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalciumExecutor", "workspace"),
            };
            foreach (string d in candidateDirs)
            {
                try { Directory.CreateDirectory(d); } catch { }
                try
                {
                    string stale = Path.Combine(d, "calcium_bench.txt");
                    if (File.Exists(stale)) File.Delete(stale);
                }
                catch { }
            }

            PostLog("Dispatching sUNC / UNC benchmark to attached client(s)...", "info");
            var exec = await Task.Run(() =>
            {
                string err;
                bool ok = Quorum.ExecuteScriptWithResult(script, out err);
                return new { ok, err };
            });
            if (!exec.ok)
            {
                PostToHud(new { type = "benchmarkResults", ok = false, error = exec.err ?? "Execute failed" });
                return;
            }

            string payload = null;
            string foundAt = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                foreach (string d in candidateDirs)
                {
                    string path = Path.Combine(d, "calcium_bench.txt");
                    if (File.Exists(path))
                    {
                        try
                        {
                            payload = File.ReadAllText(path, Encoding.UTF8);
                            foundAt = path;
                        }
                        catch { payload = null; }
                        break;
                    }
                }
                if (payload != null) break;
                await Task.Delay(250);
            }

            if (payload == null)
            {
                PostToHud(new { type = "benchmarkResults", ok = false, error = "Timed out waiting for workspace/calcium_bench.txt" });
                return;
            }

            string[] lines = payload
                .Replace("\r\n", "\n")
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(l => l.Contains("|"))
                .ToArray();

            try { File.Delete(foundAt); } catch { }

            PostToHud(new { type = "benchmarkResults", ok = true, lines = lines });
            PostLog("Benchmark results loaded (" + lines.Length + " checks).", "ok");
        }

        private async Task HandleFetchScriptBloxAsync(string requestId, string targetUrl)
        {
            if (string.IsNullOrEmpty(targetUrl) || !targetUrl.StartsWith("https://scriptblox.com/"))
            {
                PostToHud(new { type = "scriptBloxResult", requestId = requestId, ok = false, error = "Invalid ScriptBlox URL" });
                return;
            }
            try
            {
                string raw = await Task.Run(() =>
                {
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "CalciumExecutor/1.0");
                        return wc.DownloadString(targetUrl);
                    }
                });
                object parsed = _json.DeserializeObject(raw);
                PostToHud(new { type = "scriptBloxResult", requestId = requestId, ok = true, data = parsed });
            }
            catch (Exception ex)
            {
                PostToHud(new { type = "scriptBloxResult", requestId = requestId, ok = false, error = ex.Message });
            }
        }

        private void PostLog(string message, string level)
        {
            PostToHud(new { type = "log", message = message, level = level });
        }

        private void PostToHud(object payload)
        {
            if (_webView == null || _webView.CoreWebView2 == null || IsDisposed) return;
            string serialized = _json.Serialize(payload);
            if (InvokeRequired)
            {
                BeginInvoke((Action)(() =>
                {
                    if (_webView.CoreWebView2 != null && !IsDisposed)
                    {
                        _webView.CoreWebView2.PostWebMessageAsJson(serialized);
                    }
                }));
            }
            else
            {
                _webView.CoreWebView2.PostWebMessageAsJson(serialized);
            }
        }

        private async Task RunAutoExecScriptsAsync()
        {
            if (!Directory.Exists(_autoExecDir)) return;
            string[] files = Directory.GetFiles(_autoExecDir)
                .Where(f => f.EndsWith(".luau", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (files.Length == 0) return;

            PostLog("Running " + files.Length + " autoexec script(s)...", "info");
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                string content = File.ReadAllText(file, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(content)) continue;
                var res = await Task.Run(() =>
                {
                    string err;
                    bool ok = Quorum.ExecuteScriptWithResult(content, out err);
                    return new { ok, err };
                });
                PostLog(res.ok ? ("AutoExec ran: " + name) : ("AutoExec failed (" + name + "): " + res.err), res.ok ? "ok" : "err");
            }
        }

        private void PushLocalScripts()
        {
            Directory.CreateDirectory(_scriptsDir);
            var items = Directory.GetFiles(_scriptsDir)
                .Where(f => f.EndsWith(".luau", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .Select(f =>
                {
                    FileInfo fi = new FileInfo(f);
                    return new { name = fi.Name, size = fi.Length };
                })
                .ToArray();
            PostToHud(new { type = "localScripts", scripts = items });
        }

        private async void HandleReadLocalScript(string name, bool run)
        {
            string safeName = Path.GetFileName(name ?? "");
            if (string.IsNullOrEmpty(safeName)) return;
            string fullPath = Path.Combine(_scriptsDir, safeName);
            if (!File.Exists(fullPath))
            {
                PostLog("Script not found: " + safeName, "warn");
                return;
            }
            string content = File.ReadAllText(fullPath, Encoding.UTF8);
            if (run)
            {
                var res = await Task.Run(() =>
                {
                    string err;
                    bool ok = Quorum.ExecuteScriptWithResult(content, out err);
                    return new { ok, err };
                });
                PostLog(res.ok ? ("Executed " + safeName + ".") : (res.err ?? "Execute failed."), res.ok ? "ok" : "err");
            }
            else
            {
                PostToHud(new { type = "openFileResult", name = safeName, content = content });
            }
        }

        private void HandleSaveLocalScript(string name, string content)
        {
            string safeName = Path.GetFileName(string.IsNullOrWhiteSpace(name) ? "script.luau" : name);
            if (!safeName.EndsWith(".luau", StringComparison.OrdinalIgnoreCase)
                && !safeName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                && !safeName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                safeName += ".luau";
            }
            Directory.CreateDirectory(_scriptsDir);
            File.WriteAllText(Path.Combine(_scriptsDir, safeName), content ?? "", Encoding.UTF8);
            PostLog("Saved to scripts/" + safeName, "ok");
            PushLocalScripts();
        }

        private void HandleDeleteLocalScript(string name)
        {
            string safeName = Path.GetFileName(name ?? "");
            if (string.IsNullOrEmpty(safeName)) return;
            string fullPath = Path.Combine(_scriptsDir, safeName);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
                PostLog("Deleted scripts/" + safeName, "warn");
            }
            PushLocalScripts();
        }

        private static Icon LoadAppIcon(string baseDir)
        {
            try
            {
                string[] candidates = new[]
                {
                    Path.Combine(baseDir, "calcium.ico"),
                    Path.Combine(baseDir, "assets", "calcium.ico"),
                };
                foreach (string c in candidates)
                {
                    if (File.Exists(c)) return new Icon(c);
                }
            }
            catch { }
            return SystemIcons.Application;
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback = "")
        {
            if (dict.ContainsKey(key) && dict[key] != null) return Convert.ToString(dict[key]);
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null) return false;
            try { return Convert.ToBoolean(dict[key]); }
            catch { return false; }
        }
    }
}
