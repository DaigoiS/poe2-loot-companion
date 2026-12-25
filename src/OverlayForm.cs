using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Poe2LootCompanion {
    public class OverlayForm : Form, IDebugHost {
        private const int WM_HOTKEY = 0x0312;
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const uint MOD_ALT = 0x0001;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        private const int HK_CHECK_ITEM = 1000;
        private const int HK_TOGGLE_REFRESH = 1001;
        private const int HK_CLEAR = 1002;
        private const int HK_TOGGLE_STASH = 1003;
        private const int HK_EXIT = 1004;
        private const int HK_F2_CHECK = 1005;
        private const int HK_PRICE_CHECK = 1006;
        private const int HK_OPEN_TRADE = 1007;
        private const int HK_SETTINGS = 1008;

        private const byte VK_SHIFT = 0x10;
        private const byte VK_MENU = 0x12;
        private const byte VK_CONTROL = 0x11;
        private const byte VK_C = 0x43;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const int LLKHF_INJECTED = 0x10;
        private const int LLKHF_ALTDOWN = 0x20;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT {
            public int X;
            public int Y;
        }

        private AppConfig _config;
        private readonly TradeService _tradeService;
        private readonly OcrEngineWrapper _gridHelper;
        private StatMatrix _statMatrix;
        private BuildProfile _buildProfile;
        private List<DecodedTradeRule> _rules;
        private readonly string _baseDir;
        private DebugBridge _debugBridge;

        private readonly Dictionary<string, CellEvalResult> _cellMap = new Dictionary<string, CellEvalResult>();
        private readonly List<CellEvalResult> _uniqueResults = new List<CellEvalResult>();
        private readonly object _lock = new object();

        private bool _overlayVisible = true;
        private bool _useQuadStash = true;
        private bool _manualStashOverride = false;
        private bool _isRefreshingSnapshot = false;
        private DateTime _lastSnapshotUtc = DateTime.MinValue;
        private string _statusMessage = UiText.T("Loading rates...", "Загрузка курсов...");
        private string _lastFeedback = null;
        private CellEvalResult _lastEval = null;

        private DateTime _lastClipProcessedUtc = DateTime.MinValue;
        private string _lastClipHash = null;
        private Point _lastClipCursor = Point.Empty;
        private string _lastOpenedTradeUrl = null;
        private DateTime _lastOpenedTradeUtc = DateTime.MinValue;
        private Point _pendingCursor = Point.Empty;
        private DateTime _pendingTriggerUtc = DateTime.MinValue;
        private int _triggerSeq = 0;
        private volatile int _handledSeq = 0;
        private bool _gfnOcrBusy = false;
        private bool _priceCheckBusy = false;
        private bool _suppressDrawForCapture = false;
        private string _lastSourceMode = "HYBRID (CLIP/GFN)";
        private readonly string _debugCropDir;
        private System.Windows.Forms.Timer _topMostTimer;
        private int _lastRenderedCooldownSec = 0;
        private IntPtr _kbHookId = IntPtr.Zero;
        private LowLevelKeyboardProc _kbHookProc;
        private readonly Dictionary<int, DateTime> _lastActionUtc = new Dictionary<int, DateTime>();
        private readonly object _actionDebounceLock = new object();

        private NotifyIcon _trayIcon;
        private volatile bool _settingsOpen = false;
        private readonly HashSet<int> _swallowedVks = new HashSet<int>();
        private HotkeyBinding _hkOcr;
        private HotkeyBinding _hkClip;
        private HotkeyBinding _hkPriceCheck;
        private HotkeyBinding _hkOpenTrade;
        private HotkeyBinding _hkToggle;
        private HotkeyBinding _hkClear;
        private HotkeyBinding _hkToggleStash;
        private HotkeyBinding _hkSettings;
        private HotkeyBinding _hkExit;

        private bool AllowActionDebounce(int actionId, double minMs = 260.0) {
            lock (_actionDebounceLock) {
                DateTime now = DateTime.UtcNow;
                DateTime prev;
                if (_lastActionUtc.TryGetValue(actionId, out prev) && (now - prev).TotalMilliseconds < minMs) {
                    return false;
                }
                _lastActionUtc[actionId] = now;
                return true;
            }
        }

        public OverlayForm(AppConfig config, TradeService tradeService, OcrEngineWrapper gridHelper, StatMatrix statMatrix, List<DecodedTradeRule> rules, string baseDir, BuildProfile buildProfile = null) {
            _config = config;
            _tradeService = tradeService;
            _gridHelper = gridHelper;
            _statMatrix = statMatrix;
            _buildProfile = buildProfile ?? BuildProfile.Load(System.IO.Path.Combine(baseDir, "build_profile.json"));
            _rules = rules;
            _baseDir = baseDir;
            _debugCropDir = (config.Logging != null && config.Logging.SaveDebugCrops)
                ? System.IO.Path.Combine(baseDir, "logs", "crops")
                : null;

            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            this.Text = "PoE2 Loot Companion";
            try {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) this.Icon = appIcon;
            } catch { }
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = bounds;
            this.BackColor = Color.Magenta;
            this.TransparencyKey = Color.Magenta;
            this.DoubleBuffered = true;

            _useQuadStash = config.StashQuad != null && config.StashQuad.Enabled;
            ReloadHotkeysFromConfig();

            // Gently keep overlay above GFN / Borderless Fullscreen without stealing focus,
            // and live-refresh API cooldown pill so 'API пауза Xс' counts down and clears automatically!
            _topMostTimer = new System.Windows.Forms.Timer();
            _topMostTimer.Interval = 1500;
            _topMostTimer.Tick += (s, ev) => {
                if (_overlayVisible && _config.Overlay != null && _config.Overlay.KeepTopMost && this.IsHandleCreated) {
                    SetWindowPos(this.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                if (_overlayVisible && _tradeService != null) {
                    int cd = _tradeService.GetSearchCooldownSeconds();
                    if (cd != _lastRenderedCooldownSec) {
                        this.Invalidate();
                    }
                }
            };
        }

        protected override CreateParams CreateParams {
            get {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_TRANSPARENT (click-through) | WS_EX_TOPMOST | WS_EX_TOOLWINDOW (hide from Taskbar, Alt+Tab, Task View) | WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000008 | 0x00000080 | 0x08000000;
                cp.ExStyle &= ~0x00040000; // Strip WS_EX_APPWINDOW
                return cp;
            }
        }

        protected override bool ShowWithoutActivation {
            get { return true; }
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            if (_config.Overlay != null && _config.Overlay.ExcludeFromCapture) {
                try { SetWindowDisplayAffinity(this.Handle, WDA_EXCLUDEFROMCAPTURE); } catch { }
                Logger.Info("Overlay affinity: WDA_EXCLUDEFROMCAPTURE");
            } else {
                Logger.Info("Overlay affinity: WDA_NONE (visible to Discord overlay & screen share, ZERO flicker)");
            }

            AddClipboardFormatListener(this.Handle);

            // Install WH_KEYBOARD_LL so F2 and Alt+D ALWAYS work inside GeForce NOW & even when another app registered Alt+D!
            _kbHookProc = KeyboardHookCallback;
            using (var curProc = System.Diagnostics.Process.GetCurrentProcess())
            using (var curMod = curProc.MainModule) {
                _kbHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _kbHookProc, GetModuleHandle(curMod.ModuleName), 0);
            }
            Logger.Info("Low-Level Keyboard Hook (GFN-safe): " + (_kbHookId != IntPtr.Zero ? "ACTIVE" : "FAILED err=" + Marshal.GetLastWin32Error()));

            RegisterAllHotkeys();
            InitTrayIcon();

            Logger.Info(string.Format("Mode: {0} | Lang: {1} | Hotkeys: OCR={2} Clip={3} Price={4} Site={5} Hide={6} Clear={7} Grid={8} Settings={9} Exit={10}",
                (_config.Overlay == null || _config.Overlay.GfnOcrFallback) ? "Hybrid Clipboard + GFN OCR" : "Local Clipboard Only",
                _config.GameLanguage ?? "en",
                _hkOcr.Display, _hkClip.Display, _hkPriceCheck.Display, _hkOpenTrade.Display,
                _hkToggle.Display, _hkClear.Display, _hkToggleStash.Display, _hkSettings.Display, _hkExit.Display));
            if (_config.Logging != null && _config.Logging.EnableDebugBridge) {
                _debugBridge = new DebugBridge(_baseDir, this);
                _debugBridge.Start();
            } else {
                Logger.Info("Live Debug Bridge: DISABLED (config.logging.enableDebugBridge=false)");
            }
            _topMostTimer.Start();
            TriggerFreshSnapshotAsync();
        }

        private void ReloadHotkeysFromConfig() {
            var hk = _config.Hotkeys ?? new HotkeyConfig();
            _hkOcr = HotkeyBinding.Parse(hk.CheckItemOcr, "F2");
            _hkClip = HotkeyBinding.Parse(hk.CheckItemClipboard, "Alt+D");
            _hkPriceCheck = HotkeyBinding.Parse(hk.SmartPriceCheck, "Alt+W");
            _hkOpenTrade = HotkeyBinding.Parse(hk.OpenTradeInBrowser, "Alt+E");
            _hkToggle = HotkeyBinding.Parse(hk.ToggleScanAndRefresh, "Alt+Q");
            _hkClear = HotkeyBinding.Parse(hk.ClearHighlights, "Alt+C");
            _hkToggleStash = HotkeyBinding.Parse(hk.ToggleStashGrid, "Alt+T");
            _hkSettings = HotkeyBinding.Parse(hk.OpenSettings, "Alt+S");
            _hkExit = HotkeyBinding.Parse(hk.Exit, "Alt+X");
        }

        private void RegisterAllHotkeys() {
            if (!this.IsHandleCreated) return;
            UnregisterAllHotkeys();
            bool okF2 = _hkOcr.IsValid && RegisterHotKey(this.Handle, HK_F2_CHECK, _hkOcr.Win32Modifiers, (uint)_hkOcr.VkCode);
            bool okD = _hkClip.IsValid && RegisterHotKey(this.Handle, HK_CHECK_ITEM, _hkClip.Win32Modifiers, (uint)_hkClip.VkCode);
            bool okW = _hkPriceCheck.IsValid && RegisterHotKey(this.Handle, HK_PRICE_CHECK, _hkPriceCheck.Win32Modifiers, (uint)_hkPriceCheck.VkCode);
            bool okE = _hkOpenTrade.IsValid && RegisterHotKey(this.Handle, HK_OPEN_TRADE, _hkOpenTrade.Win32Modifiers, (uint)_hkOpenTrade.VkCode);
            bool okQ = _hkToggle.IsValid && RegisterHotKey(this.Handle, HK_TOGGLE_REFRESH, _hkToggle.Win32Modifiers, (uint)_hkToggle.VkCode);
            bool okC = _hkClear.IsValid && RegisterHotKey(this.Handle, HK_CLEAR, _hkClear.Win32Modifiers, (uint)_hkClear.VkCode);
            bool okT = _hkToggleStash.IsValid && RegisterHotKey(this.Handle, HK_TOGGLE_STASH, _hkToggleStash.Win32Modifiers, (uint)_hkToggleStash.VkCode);
            bool okS = _hkSettings.IsValid && RegisterHotKey(this.Handle, HK_SETTINGS, _hkSettings.Win32Modifiers, (uint)_hkSettings.VkCode);
            bool okX = _hkExit.IsValid && RegisterHotKey(this.Handle, HK_EXIT, _hkExit.Win32Modifiers, (uint)_hkExit.VkCode);
            Logger.Info(string.Format("RegisterHotKey: {0}={1} {2}={3} {4}={5} {6}={7} {8}={9} {10}={11} {12}={13} {14}={15} {16}={17}",
                _hkOcr.Display, okF2, _hkClip.Display, okD, _hkPriceCheck.Display, okW, _hkOpenTrade.Display, okE,
                _hkToggle.Display, okQ, _hkClear.Display, okC, _hkToggleStash.Display, okT, _hkSettings.Display, okS, _hkExit.Display, okX));
        }

        private void UnregisterAllHotkeys() {
            if (!this.IsHandleCreated) return;
            UnregisterHotKey(this.Handle, HK_F2_CHECK);
            UnregisterHotKey(this.Handle, HK_CHECK_ITEM);
            UnregisterHotKey(this.Handle, HK_TOGGLE_REFRESH);
            UnregisterHotKey(this.Handle, HK_CLEAR);
            UnregisterHotKey(this.Handle, HK_TOGGLE_STASH);
            UnregisterHotKey(this.Handle, HK_EXIT);
            UnregisterHotKey(this.Handle, HK_PRICE_CHECK);
            UnregisterHotKey(this.Handle, HK_OPEN_TRADE);
            UnregisterHotKey(this.Handle, HK_SETTINGS);
        }

        private void InitTrayIcon() {
            try {
                if (_trayIcon != null) {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
                var menu = new ContextMenuStrip();
                var miSettings = new ToolStripMenuItem(UiText.T("Settings (language & hotkeys)", "⚙  Настройки (язык и хоткеи)"));
                miSettings.Click += (s, ev) => OpenSettingsDialog("Tray");
                var miUpdate = new ToolStripMenuItem(UiText.T("Check for updates (v" + AppVersion.Current + ")", "↻  Проверить обновления (v" + AppVersion.Current + ")"));
                miUpdate.Click += (s, ev) => CheckAndInstallUpdateFromTray();
                var miToggle = new ToolStripMenuItem(UiText.T("Show / hide overlay", "Показать / скрыть оверлей"));
                miToggle.Click += (s, ev) => ToggleOverlayVisibility("Tray");
                var miClear = new ToolStripMenuItem(UiText.T("Clear grid highlights", "Сбросить рамки на сетке"));
                miClear.Click += (s, ev) => ClearAllHighlights("Tray");
                var miGrid = new ToolStripMenuItem(UiText.T("Toggle stash grid (24x24 / 12x12)", "Переключить сетку сундука (24×24 / 12×12)"));
                miGrid.Click += (s, ev) => ToggleStashGridMode("Tray");
                var miExit = new ToolStripMenuItem(UiText.T("Exit", "Выход"));
                miExit.Click += (s, ev) => ExitOverlay("Tray");

                menu.Items.Add(miSettings);
                menu.Items.Add(miUpdate);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(miToggle);
                menu.Items.Add(miClear);
                menu.Items.Add(miGrid);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(miExit);

                _trayIcon = new NotifyIcon {
                    Icon = this.Icon ?? SystemIcons.Application,
                    Text = UiText.T("PoE2 Loot Companion (double-click for settings)", "PoE2 Loot Companion (кликни 2× для настроек)"),
                    ContextMenuStrip = menu,
                    Visible = true
                };
                _trayIcon.DoubleClick += (s, ev) => OpenSettingsDialog("TrayDoubleClick");
            } catch (Exception ex) {
                Logger.Warn("Tray icon init skipped: " + ex.Message);
            }
        }

        private void CheckAndInstallUpdateFromTray() {
            string repo = AutoUpdater.ResolveRepo(_config);
            if (string.IsNullOrEmpty(repo)) {
                MessageBox.Show(UiText.T("GitHub repository is not configured (updateRepo in config.json).", "Не указан GitHub-репозиторий (updateRepo в config.json)."), "PoE2 Loot Companion", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetFeedbackAndRedraw(UiText.T("Checking GitHub for updates...", "Проверяю обновления на GitHub..."));
            Task.Run(() => {
                var check = AutoUpdater.CheckLatestRelease(repo);
                try {
                    this.BeginInvoke((Action)(() => {
                        if (!check.Success) {
                            SetFeedbackAndRedraw(check.Error ?? UiText.T("Update check failed", "Ошибка проверки обновлений"));
                            return;
                        }
                        if (!check.UpdateAvailable) {
                            SetFeedbackAndRedraw(UiText.T("Already up to date (v" + check.CurrentVersion + ")", "Установлена актуальная версия (v" + check.CurrentVersion + ")"));
                            return;
                        }
                        string msg = UiText.T(
                            string.Format("New version {0} is available (current v{1}).\nInstall and restart?", check.TagName, check.CurrentVersion),
                            string.Format("Доступна новая версия {0} (сейчас v{1}).\nУстановить и перезапустить?", check.TagName, check.CurrentVersion));
                        if (MessageBox.Show(msg, UiText.T("PoE2 Loot Companion Update", "Обновление PoE2 Loot Companion"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) {
                            SetFeedbackAndRedraw(UiText.T("Downloading update " + check.TagName + "...", "Скачиваю обновление " + check.TagName + "..."));
                            Task.Run(() => {
                                try {
                                    AutoUpdater.DownloadAndLaunchInstaller(check, _baseDir, s => SetFeedbackAndRedraw(s));
                                    this.BeginInvoke((Action)(() => ExitOverlay("AutoUpdate")));
                                } catch (Exception ex) {
                                    Logger.Error("Tray auto-update failed: " + ex);
                                    SetFeedbackAndRedraw(UiText.T("Update error: ", "Ошибка обновления: ") + ex.Message);
                                }
                            });
                        }
                    }));
                } catch { }
            });
        }

        private void OpenSettingsDialog(string source) {
            if (_settingsOpen) return;
            _settingsOpen = true;
            _swallowedVks.Clear();
            UnregisterAllHotkeys();
            Logger.Info(source + " -> opening SettingsForm");
            try {
                using (var dlg = new SettingsForm(_config, _baseDir, () => ExitOverlay("AutoUpdate"))) {
                    if (dlg.ShowDialog() == DialogResult.OK) {
                        string cfgPath = System.IO.Path.Combine(_baseDir, "config.json");
                        Program.SaveUserSettings(cfgPath, _config);
                        UiText.SetLanguage(_config.GameLanguage);
                        _tradeService.GameLanguage = _config.GameLanguage ?? "en";
                        ReloadHotkeysFromConfig();
                        InitTrayIcon();
                        Task.Run(() => _tradeService.EnsureUniqueCatalogLoaded());
                        Logger.Info(string.Format("Settings applied: lang={0}, gfn={1}, minPrice={2}",
                            _config.GameLanguage, _config.Overlay.GfnOcrFallback, _config.Pricing.FormatThresholdShort()));
                        this.Invalidate();
                    }
                }
            } catch (Exception ex) {
                Logger.Error("SettingsForm error: " + ex);
            } finally {
                RegisterAllHotkeys();
                _settingsOpen = false;
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam) {
            // Keep hook callback ultra-fast (NO file I/O / Logger inside hook!) so Windows never evicts WH_KEYBOARD_LL.
            if (!_settingsOpen && nCode >= 0) {
                int msg = wParam.ToInt32();
                int vkCode = Marshal.ReadInt32(lParam, 0);
                int flags = Marshal.ReadInt32(lParam, 8);

                // Ignore our own synthetic keybd_event presses (Alt-Inspect / Ctrl+C)!
                if ((flags & LLKHF_INJECTED) != 0) {
                    return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
                }

                // Release swallowed key cleanly on physical key-up so PoE2 WASD never sees stray W/D/S/E/Q!
                if (msg == WM_KEYUP || msg == WM_SYSKEYUP) {
                    if (_swallowedVks.Remove(vkCode)) {
                        return (IntPtr)1;
                    }
                    return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
                }

                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN) {
                    // Swallow OS key-repeat of an already-swallowed hotkey even if user released Alt slightly before W!
                    if (_swallowedVks.Contains(vkCode)) {
                        return (IntPtr)1;
                    }

                    bool altDown = (flags & LLKHF_ALTDOWN) != 0 || (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                    bool ctrlDown = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                    bool shiftDown = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

                    if (_overlayVisible && _hkOcr != null && _hkOcr.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_F2_CHECK, 260)) {
                            POINT pt;
                            Point cur = GetCursorPos(out pt) ? new Point(pt.X, pt.Y) : Point.Empty;
                            try {
                                this.BeginInvoke((Action)(() => {
                                    Logger.Info("Hook key " + _hkOcr.Display + " pressed -> direct GFN OCR check");
                                    RunSingleShotGfnOcr(cur);
                                }));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_overlayVisible && _hkClip != null && _hkClip.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_CHECK_ITEM, 260)) {
                            try {
                                this.BeginInvoke((Action)(() => {
                                    Logger.Info("Hook key " + _hkClip.Display + " pressed -> clipboard/hybrid check");
                                    TriggerSingleItemCopy();
                                }));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_overlayVisible && _hkPriceCheck != null && _hkPriceCheck.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_PRICE_CHECK, 400)) {
                            try {
                                this.BeginInvoke((Action)(() => TriggerSmartPriceCheck("Hook " + _hkPriceCheck.Display, false)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_overlayVisible && _hkOpenTrade != null && _hkOpenTrade.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_OPEN_TRADE, 1500)) {
                            try {
                                this.BeginInvoke((Action)(() => TriggerSmartPriceCheck("Hook " + _hkOpenTrade.Display, true)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_hkToggle != null && _hkToggle.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_TOGGLE_REFRESH, 260)) {
                            try {
                                this.BeginInvoke((Action)(() => ToggleOverlayVisibility("Hook " + _hkToggle.Display)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_overlayVisible && _hkClear != null && _hkClear.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_CLEAR, 260)) {
                            try {
                                this.BeginInvoke((Action)(() => ClearAllHighlights("Hook " + _hkClear.Display)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_overlayVisible && _hkToggleStash != null && _hkToggleStash.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_TOGGLE_STASH, 260)) {
                            try {
                                this.BeginInvoke((Action)(() => ToggleStashGridMode("Hook " + _hkToggleStash.Display)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_hkSettings != null && _hkSettings.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_SETTINGS, 350)) {
                            try {
                                this.BeginInvoke((Action)(() => OpenSettingsDialog("Hook " + _hkSettings.Display)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    } else if (_hkExit != null && _hkExit.Matches(vkCode, altDown, ctrlDown, shiftDown)) {
                        _swallowedVks.Add(vkCode);
                        if (AllowActionDebounce(HK_EXIT, 260)) {
                            try {
                                this.BeginInvoke((Action)(() => ExitOverlay("Hook " + _hkExit.Display)));
                            } catch { }
                        }
                        return (IntPtr)1;
                    }
                }
            }
            return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
        }

        private void ToggleOverlayVisibility(string source) {
            _overlayVisible = !_overlayVisible;
            Logger.Info(source + " -> overlayVisible=" + _overlayVisible);
            if (_overlayVisible && _config.Scan.RefreshSnapshotOnToggle &&
                (DateTime.UtcNow - _lastSnapshotUtc).TotalMinutes >= 5.0) {
                TriggerFreshSnapshotAsync();
            }
            this.Invalidate();
        }

        private void ClearAllHighlights(string source) {
            lock (_lock) {
                _cellMap.Clear();
                _uniqueResults.Clear();
                _lastEval = null;
                _lastFeedback = null;
            }
            _manualStashOverride = false;
            _lastClipHash = null;
            Logger.Info(source + " -> cleared highlights");
            this.Invalidate();
        }

        private void ToggleStashGridMode(string source) {
            _useQuadStash = !_useQuadStash;
            _manualStashOverride = true;
            lock (_lock) {
                _cellMap.Clear();
                _uniqueResults.Clear();
                _lastEval = null;
                _lastFeedback = null;
            }
            _statusMessage = _useQuadStash ? "Stash grid: Quad (24x24)" : "Stash grid: Normal (12x12)";
            Logger.Info(source + " -> manual stash grid=" + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
            this.Invalidate();
        }

        private void ExitOverlay(string source) {
            Logger.Info(source + " -> exiting");
            this.Close();
        }

        private void TriggerSmartPriceCheck(string source, bool openInBrowserAfter) {
            if (!_overlayVisible) return;
            CellEvalResult target;
            lock (_lock) {
                target = _lastEval;
            }

            // If user pressed Alt+E and we ALREADY have a live TradeUrl for the current card, open it instantly!
            if (openInBrowserAfter && target != null && target.LivePriceCheck != null && !string.IsNullOrEmpty(target.LivePriceCheck.TradeUrl)) {
                OpenTradeUrlInBrowser(target.LivePriceCheck.TradeUrl, source);
                return;
            }

            if (target == null || target.Item == null) {
                bool gfnOn = _config.Overlay == null || _config.Overlay.GfnOcrFallback;
                if (!gfnOn) {
                    SetFeedbackAndRedraw(UiText.T(
                        "Evaluate an item first (" + _hkClip.Display + " or Ctrl+C), then press " + _hkPriceCheck.Display,
                        "Сначала оцени предмет (" + _hkClip.Display + " или Ctrl+C), затем нажми " + _hkPriceCheck.Display));
                    return;
                }
                // No scanned card yet -> scan hovered item first, then auto-run Smart Price Check!
                Logger.Info(source + " -> no lastEval yet, scanning hovered item first + auto Smart PriceCheck");
                POINT pt;
                Point cur = GetCursorPos(out pt) ? new Point(pt.X, pt.Y) : Point.Empty;
                RunSingleShotGfnOcr(cur, null, null, true, openInBrowserAfter);
                return;
            }

            Logger.Info(source + " -> Smart PriceCheck for '" + (target.Item.Title ?? target.Item.BaseType) + "' (openBrowser=" + openInBrowserAfter + ")");
            ExecuteSmartPriceCheckOnEval(target, openInBrowserAfter);
        }

        private void OpenTradeUrlInBrowser(string url, string source) {
            if (string.IsNullOrEmpty(url)) return;
            DateTime now = DateTime.UtcNow;
            if (string.Equals(url, _lastOpenedTradeUrl, StringComparison.Ordinal) &&
                (now - _lastOpenedTradeUtc).TotalMilliseconds < 2000) {
                return;
            }
            _lastOpenedTradeUrl = url;
            _lastOpenedTradeUtc = now;
            try {
                Logger.Info(source + " -> opening Trade URL: " + url);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            } catch (Exception ex) {
                Logger.Warn("Failed to open Trade URL in browser: " + ex.Message);
            }
        }

        private void ExecuteSmartPriceCheckOnEval(CellEvalResult target, bool openInBrowserAfter) {
            if (target == null || target.Item == null || _priceCheckBusy) return;
            _priceCheckBusy = true;

            string title = !string.IsNullOrEmpty(target.Item.Title) ? target.Item.Title : (target.Item.BaseType ?? target.Item.Category);
            SetFeedbackAndRedraw(UiText.T("Smart price check: ", "Умный прайсчек (ценные статы): ") + title + "...");

            Task.Run(() => {
                try {
                    string league = (_rules != null && _rules.Count > 0 && !string.IsNullOrEmpty(_rules[0].League))
                        ? _rules[0].League
                        : (_statMatrix != null && !string.IsNullOrEmpty(_statMatrix.League) ? _statMatrix.League : "Conquerors of Wraeclast");

                    var mat = target.Matrix ?? (_statMatrix != null ? _statMatrix.Assess(target.Item) : null);
                    var snap = _tradeService.SmartPriceCheckItem(target.Item, mat, league);

                    lock (_lock) {
                        target.LivePriceCheck = snap;
                        if (snap != null && snap.Samples != null && snap.Samples.Count > 0) {
                            string floorCurr = !string.IsNullOrEmpty(snap.FloorCurrency) ? snap.FloorCurrency : snap.Currency;
                            string floorCurrShort = FormatShortCurrency(floorCurr);
                            string medCurrShort = FormatShortCurrency(snap.Currency);
                            string floorStr = string.Format("{0:0.#}{1}", snap.FloorPrice, floorCurrShort);
                            string medStr = string.Format("{0:0.#}{1}", snap.MedianPrice, medCurrShort);
                            bool samePrice = string.Equals(floorCurrShort, medCurrShort, StringComparison.OrdinalIgnoreCase) &&
                                             Math.Abs(snap.FloorPrice - snap.MedianPrice) < 0.05;
                            target.PriceBig = samePrice
                                ? ("~" + medStr)
                                : string.Format("{0}–{1}", floorStr, medStr);

                            string tolPart = snap.ToleranceUsed > 0 && !snap.IsBaseCraftSearch
                                ? string.Format(" • ~{0:0}%", snap.ToleranceUsed * 100.0)
                                : "";
                            target.PriceSub = string.Format(UiText.T("{0} lots{1}", "{0} лотов{1}"), snap.TotalListings, tolPart);
                            target.ShortSlotTag = medStr;

                            double minChaos = (_config != null && _config.Pricing != null)
                                ? _config.Pricing.GetEffectiveMinChaos(_tradeService.CurrentRates)
                                : 1.0;
                            string minLabel = (_config != null && _config.Pricing != null)
                                ? _config.Pricing.FormatThresholdShort()
                                : "1c";
                            string openKey = _hkOpenTrade != null ? _hkOpenTrade.Display : "Alt+E";
                            if (target.Verdict == EvalVerdict.Check) {
                                if (snap.MedianPriceChaos >= minChaos) {
                                    target.Verdict = EvalVerdict.SellNow;
                                    target.FriendlyTip = string.Format(UiText.T(
                                        "Price check confirmed (~{0}, {1} lots). Press {2} to open on trade.",
                                        "Прайсчек подтвердил цену (~{0}, {1} лотов). {2} — открыть на сайте."), medStr, snap.TotalListings, openKey);
                                } else if (snap.TotalListings >= 3) {
                                    target.Verdict = EvalVerdict.Junk;
                                    target.JunkReview = string.Format(UiText.T(
                                        "Price check: cheap listing (~{0} < {1}, {2} lots).",
                                        "Прайсчек: дешёвый лот (~{0} < {1}, {2} лотов)."), medStr, minLabel, snap.TotalListings);
                                }
                            } else if (target.Verdict == EvalVerdict.Craft && snap.IsBaseCraftSearch && snap.MedianPriceChaos >= minChaos * 3.0) {
                                target.FriendlyTip = string.Format(UiText.T(
                                    "Base alone sells for ~{0} ({1} lots) - sell as base or craft. Press {2} for trade.",
                                    "Сама база стоит ~{0} ({1} лотов) — можно продать базой или крафтить. {2} — сайт."), medStr, snap.TotalListings, openKey);
                            }
                        }
                        _lastFeedback = null;
                        _lastEval = target;
                    }

                    string filterLog = (snap != null && snap.AppliedFilters != null) ? string.Join(", ", snap.AppliedFilters.ToArray()) : "";
                    Logger.Info(string.Format("SMART PRICECHECK '{0}' [{1} {2}] -> lots={3} floor={4:0.##} {5} med={6:0.##} {7} (step={8} tol={9:0%} ignored={10}) filters=[{11}] url={12}",
                        title, target.Item.Rarity, target.Item.Category,
                        snap != null ? snap.TotalListings : 0,
                        snap != null ? snap.FloorPrice : 0,
                        snap != null ? (!string.IsNullOrEmpty(snap.FloorCurrency) ? snap.FloorCurrency : (snap.Currency ?? "")) : "",
                        snap != null ? snap.MedianPrice : 0,
                        snap != null ? (snap.Currency ?? "") : "",
                        snap != null ? snap.RelaxationStep : 0,
                        snap != null ? snap.ToleranceUsed : 0,
                        snap != null ? snap.IgnoredModCount : 0,
                        filterLog,
                        snap != null ? (snap.TradeUrl ?? "") : ""));

                    if (openInBrowserAfter && snap != null && !string.IsNullOrEmpty(snap.TradeUrl)) {
                        OpenTradeUrlInBrowser(snap.TradeUrl, "SmartPriceCheck");
                    }
                } catch (Exception ex) {
                    Logger.Error("Smart PriceCheck error: " + ex);
                    lock (_lock) { _lastFeedback = UiText.T("Price check error: ", "Ошибка прайсчека: ") + ex.Message; }
                } finally {
                    _priceCheckBusy = false;
                    try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
                }
            });
        }

        private static string FormatShortCurrency(string curr) {
            if (string.IsNullOrEmpty(curr)) return "";
            string c = curr.ToLowerInvariant();
            if (c == "divine") return " div";
            if (c == "chaos") return "c";
            if (c == "exalted") return "ex";
            if (c == "mirror") return " mir";
            if (c == "annul") return " ann";
            return " " + c;
        }

        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (_trayIcon != null) {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_debugBridge != null) {
                _debugBridge.Dispose();
                _debugBridge = null;
            }
            _topMostTimer.Stop();
            if (_kbHookId != IntPtr.Zero) {
                UnhookWindowsHookEx(_kbHookId);
                _kbHookId = IntPtr.Zero;
            }
            RemoveClipboardFormatListener(this.Handle);
            UnregisterAllHotkeys();
            Logger.Info("Overlay closed cleanly.");
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m) {
            if (m.Msg == WM_HOTKEY && !_settingsOpen) {
                int id = m.WParam.ToInt32();
                if (id == HK_F2_CHECK) {
                    if (_overlayVisible && AllowActionDebounce(HK_F2_CHECK, 260)) {
                        Logger.Info("WM_HOTKEY " + _hkOcr.Display + " -> direct GFN OCR check");
                        POINT pt;
                        Point cur = GetCursorPos(out pt) ? new Point(pt.X, pt.Y) : Point.Empty;
                        RunSingleShotGfnOcr(cur);
                    }
                } else if (id == HK_CHECK_ITEM) {
                    if (_overlayVisible && AllowActionDebounce(HK_CHECK_ITEM, 260)) {
                        Logger.Info("WM_HOTKEY " + _hkClip.Display + " -> clipboard/hybrid check");
                        TriggerSingleItemCopy();
                    }
                } else if (id == HK_TOGGLE_REFRESH) {
                    if (AllowActionDebounce(HK_TOGGLE_REFRESH, 260)) {
                        ToggleOverlayVisibility("WM_HOTKEY " + _hkToggle.Display);
                    }
                } else if (id == HK_CLEAR) {
                    if (_overlayVisible && AllowActionDebounce(HK_CLEAR, 260)) {
                        ClearAllHighlights("WM_HOTKEY " + _hkClear.Display);
                    }
                } else if (id == HK_TOGGLE_STASH) {
                    if (_overlayVisible && AllowActionDebounce(HK_TOGGLE_STASH, 260)) {
                        ToggleStashGridMode("WM_HOTKEY " + _hkToggleStash.Display);
                    }
                } else if (id == HK_EXIT) {
                    if (AllowActionDebounce(HK_EXIT, 260)) {
                        ExitOverlay("WM_HOTKEY " + _hkExit.Display);
                    }
                } else if (id == HK_PRICE_CHECK) {
                    if (_overlayVisible && AllowActionDebounce(HK_PRICE_CHECK, 400)) {
                        TriggerSmartPriceCheck("WM_HOTKEY " + _hkPriceCheck.Display, false);
                    }
                } else if (id == HK_OPEN_TRADE) {
                    if (_overlayVisible && AllowActionDebounce(HK_OPEN_TRADE, 1500)) {
                        TriggerSmartPriceCheck("WM_HOTKEY " + _hkOpenTrade.Display, true);
                    }
                } else if (id == HK_SETTINGS) {
                    if (AllowActionDebounce(HK_SETTINGS, 350)) {
                        OpenSettingsDialog("WM_HOTKEY " + _hkSettings.Display);
                    }
                }
            } else if (m.Msg == WM_CLIPBOARDUPDATE) {
                OnClipboardUpdated();
            }
            base.WndProc(ref m);
        }

        // Hybrid Local + GeForce NOW flow on Alt+D:
        // 1) Sends 1 Ctrl+C (0 server actions, exact Exiled Exchange 2 pattern) -> instant clipboard read on local PoE2.
        // 2) If clipboard didn't receive a PoE2 item within gfnFallbackWaitMs (e.g. cloud GFN doesn't sync clipboard),
        //    automatically runs ONE single-shot screen OCR on the hovered tooltip (ZERO looping flicker!).
        private void TriggerSingleItemCopy() {
            POINT pt;
            Point capturedCursor = Point.Empty;
            if (GetCursorPos(out pt)) {
                capturedCursor = new Point(pt.X, pt.Y);
                _pendingCursor = capturedCursor;
                _pendingTriggerUtc = DateTime.UtcNow;
            }
            _lastClipHash = null;
            int mySeq = Interlocked.Increment(ref _triggerSeq);

            Task.Run(() => {
                // Release Alt & Shift so PoE2 receives clean Ctrl+C, then send Ctrl+C once
                keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                Thread.Sleep(15);
                keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
                Thread.Sleep(10);
                keybd_event(VK_C, 0, 0, UIntPtr.Zero);
                Thread.Sleep(10);
                keybd_event(VK_C, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                Thread.Sleep(10);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);

                bool enableGfn = _config.Overlay == null || _config.Overlay.GfnOcrFallback;
                if (!enableGfn) return;

                int waitMs = (_config.Overlay != null && _config.Overlay.GfnFallbackWaitMs > 0) ? _config.Overlay.GfnFallbackWaitMs : 180;
                Thread.Sleep(waitMs);

                // If local PoE2 already handled this trigger via clipboard, we're done!
                if (_handledSeq >= mySeq) return;

                Logger.Info("No clipboard item after " + waitMs + "ms -> triggering single-shot GFN OCR fallback at " + capturedCursor);
                try {
                    this.BeginInvoke((Action)(() => RunSingleShotGfnOcr(capturedCursor)));
                } catch { }
            });
        }

        private void SetFeedbackAndRedraw(string msg) {
            lock (_lock) {
                _lastFeedback = msg;
            }
            try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
        }

        private void RunSingleShotGfnOcr(Point cursor, bool? overrideHoldAlt = null, TaskCompletionSource<DebugCaptureRecord> debugTcs = null, bool autoPriceCheckAfter = false, bool openTradeAfter = false) {
            if (_gfnOcrBusy || (!_overlayVisible && debugTcs == null)) {
                if (debugTcs != null) debugTcs.TrySetResult(null);
                return;
            }
            _gfnOcrBusy = true;
            _lastSourceMode = "GFN OCR";

            var swTotal = System.Diagnostics.Stopwatch.StartNew();
            var swStage = System.Diagnostics.Stopwatch.StartNew();
            var timings = new OcrStageTimings();

            int sw = this.Width;
            int sh = this.Height;
            int rw = _config.ReferenceResolution.Width;
            int rh = _config.ReferenceResolution.Height;

            // Single-shot Alt-Inspect capture (2.1-2.2):
            // Assume Alt is NOT held by default -> hold Alt, wait gfnAltHoldMs, take ONE screenshot (tooltip + grid)!
            bool autoAlt = overrideHoldAlt.HasValue ? overrideHoldAlt.Value : (_config.Overlay == null || _config.Overlay.AutoHoldAltOnF2);
            bool pressedAlt = false;
            int altWaitMs = (_config.Overlay != null && _config.Overlay.GfnAltHoldMs > 0) ? _config.Overlay.GfnAltHoldMs : 140;

            Bitmap frameBmp = null;
            bool needHide = _config.Overlay != null && !_config.Overlay.ExcludeFromCapture && _config.Overlay.HideDuringOcrCapture;
            try {
                // Keep overlay Opacity=1.0 during Alt wait so Windows 11 DWM NEVER switches GeForce NOW into DirectFlip/MPO (fixes 10KB black frames!)
                bool altAlreadyDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                if (autoAlt && !altAlreadyDown) {
                    keybd_event(VK_MENU, 0x38, 0, UIntPtr.Zero);
                    pressedAlt = true;
                    Thread.Sleep(altWaitMs);
                }

                // Hide overlay cards/boxes via _suppressDrawForCapture (keeping a tiny 2x2 opaque DWM anchor pixel in bottom-right corner)
                // instead of Opacity=0.0, with automatic all-black retry guard!
                const int maxCapAttempts = 3;
                for (int attempt = 1; attempt <= maxCapAttempts; attempt++) {
                    if (needHide) {
                        _suppressDrawForCapture = true;
                        this.Refresh();
                        Thread.Sleep(attempt == 1 ? 15 : 22);
                    }
                    Bitmap candidate = _gridHelper.CaptureFullScreen(sw, sh);
                    if (!OcrEngineWrapper.IsFrameAllBlack(candidate)) {
                        frameBmp = candidate;
                        if (attempt > 1) {
                            Logger.Info("GFN OCR DirectFlip black-frame recovery succeeded on attempt " + attempt);
                        }
                        break;
                    }
                    Logger.Warn("GFN OCR captured all-black DirectFlip frame (attempt " + attempt + "/" + maxCapAttempts + ") -> forcing DWM recomposite retry");
                    if (attempt < maxCapAttempts) {
                        candidate.Dispose();
                        _suppressDrawForCapture = false;
                        this.Refresh();
                        Thread.Sleep(25);
                    } else {
                        frameBmp = candidate;
                    }
                }
            } catch (Exception ex) {
                Logger.Error("GFN OCR capture failed: " + ex.Message);
                SetFeedbackAndRedraw(UiText.T("Screen capture error: ", "Ошибка захвата экрана: ") + ex.Message);
                if (frameBmp != null) frameBmp.Dispose();
                _gfnOcrBusy = false;
                if (debugTcs != null) debugTcs.TrySetResult(null);
                return;
            } finally {
                if (pressedAlt) {
                    keybd_event(VK_MENU, 0x38, KEYEVENTF_KEYUP, UIntPtr.Zero);
                }
                if (needHide) {
                    _suppressDrawForCapture = false;
                    this.Invalidate();
                }
            }
            timings.CaptureMs = swStage.Elapsed.TotalMilliseconds;

            SetFeedbackAndRedraw(UiText.T("Scanning item under cursor...", "Сканирую предмет под курсором..."));

            Task.Run(() => {
                bool recordDebug = (_debugBridge != null && _debugBridge.IsListening) || debugTcs != null;
                OcrDebugTrace ocrTrace = recordDebug ? new OcrDebugTrace() : null;
                GreenHoverDebugTrace greenTrace = recordDebug ? new GreenHoverDebugTrace() : null;
                Bitmap rawClone = null;
                try {
                    using (frameBmp) {
                        var swBg = System.Diagnostics.Stopwatch.StartNew();
                        bool isLeftPanel = cursor.X < sw / 2;
                        GridConfig activeGrid = null;
                        int startCol = -1, startRow = -1, spanW = 1, spanH = 1;
                        Rectangle itemRect = Rectangle.Empty;
                        Rectangle cellRect = new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                        bool greenDetected = false;

                        Rectangle invBounds = _config.Inventory != null && _config.Inventory.Enabled
                            ? _config.Inventory.GetScaledBounds(sw, sh, rw, rh)
                            : Rectangle.Empty;
                        Rectangle stashBounds = _config.StashQuad != null
                            ? _config.StashQuad.GetScaledBounds(sw, sh, rw, rh)
                            : Rectangle.Empty;

                        if (!invBounds.IsEmpty && invBounds.Contains(cursor)) {
                            activeGrid = _config.Inventory;
                            isLeftPanel = false;
                            bool dummyQuad;
                            greenDetected = _gridHelper.TryDetectGreenHoverBox(
                                frameBmp, _config.Inventory, rw, rh, cursor, false, null,
                                out startCol, out startRow, out spanW, out spanH, out itemRect, out dummyQuad, greenTrace);
                            if (greenDetected) {
                                cellRect = itemRect;
                                Logger.Debug(string.Format("Green hover box (Inventory): ({0},{1} {2}x{3}) rect={4}",
                                    startCol, startRow, spanW, spanH, itemRect));
                            } else {
                                Rectangle tmpCell;
                                if (_config.Inventory.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmpCell)) {
                                    cellRect = tmpCell;
                                }
                            }
                        } else if (!stashBounds.IsEmpty && stashBounds.Contains(cursor)) {
                            isLeftPanel = true;
                            Rectangle freeRect;
                            bool freeFound = _gridHelper.TryDetectFreeGreenHoverBox(frameBmp, cursor, out freeRect);
                            bool? detectedIsQuad = (_config.Overlay != null && _config.Overlay.AutoDetectStashGrid)
                                ? _gridHelper.DetectStashIsQuad(frameBmp, _config.StashQuad, rw, rh)
                                : (bool?)_useQuadStash;

                            bool inferredQuad;
                            greenDetected = _gridHelper.TryDetectGreenHoverBox(
                                frameBmp, _config.StashQuad, rw, rh, cursor, true, detectedIsQuad,
                                out startCol, out startRow, out spanW, out spanH, out itemRect, out inferredQuad, greenTrace);

                            // If free green box detects a vertically shifted left-side UI (e.g. NPC Merchant shop, shifted ~31px below Stash),
                            // prefer the pixel-exact free green rectangle instead of snapping to misaligned Stash grid lines!
                            bool useFreeOverStash = freeFound && (
                                !greenDetected ||
                                freeRect.Bottom > stashBounds.Bottom + 4 ||
                                Math.Abs(freeRect.Top - itemRect.Top) > 8 ||
                                Math.Abs(freeRect.Bottom - itemRect.Bottom) > 8);

                            if (useFreeOverStash) {
                                activeGrid = null;
                                greenDetected = true;
                                itemRect = freeRect;
                                cellRect = freeRect;
                                startCol = -1; startRow = -1;
                                Logger.Debug("Free green hover box (LeftUI/Merchant): rect=" + itemRect);
                            } else if (greenDetected) {
                                if (inferredQuad != _useQuadStash) {
                                    _useQuadStash = inferredQuad;
                                    Logger.Info("Green hover auto-detected Stash grid -> " + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
                                    ClearStashResultsLocked();
                                }
                                activeGrid = _useQuadStash ? _config.StashQuad : _config.StashNormal;
                                cellRect = itemRect;
                                Logger.Debug(string.Format("Green hover box ({0}): ({1},{2} {3}x{4}) rect={5}",
                                    activeGrid.Name, startCol, startRow, spanW, spanH, itemRect));
                            } else {
                                if (!_manualStashOverride && detectedIsQuad.HasValue && detectedIsQuad.Value != _useQuadStash) {
                                    _useQuadStash = detectedIsQuad.Value;
                                    Logger.Info("GFN auto-detected Stash grid -> " + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
                                    ClearStashResultsLocked();
                                }
                                GridConfig stash = _useQuadStash ? _config.StashQuad : _config.StashNormal;
                                Rectangle tmpCell;
                                if (stash != null && stash.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmpCell)) {
                                    activeGrid = stash;
                                    cellRect = tmpCell;
                                }
                            }
                        } else {
                            // Anywhere else on screen: Equipped gear slots, NPC Merchant bottom rows, Trade window, Crafting bench, Ritual!
                            Rectangle freeRect;
                            if (_gridHelper.TryDetectFreeGreenHoverBox(frameBmp, cursor, out freeRect)) {
                                greenDetected = true;
                                itemRect = freeRect;
                                cellRect = freeRect;
                                Logger.Debug("Free green hover box (AnySlot): rect=" + itemRect);
                            }
                        }
                        timings.GridDetectMs = swBg.Elapsed.TotalMilliseconds;

                        var ocrRes = _gridHelper.RecognizeFromFullBitmap(frameBmp, cellRect, isLeftPanel, _debugCropDir, true, ocrTrace);
                        timings.TooltipBoxMs = ocrRes.TooltipBoxMs;
                        timings.PreCropMs = ocrRes.PreCropMs;
                        timings.UpscaleMs = ocrRes.UpscaleMs;
                        timings.WinRtOcrMs = ocrRes.WinRtOcrMs;
                        timings.ColorTagMs = ocrRes.ColorTagMs;

                        if (!ocrRes.HasTooltip) {
                            timings.TotalMs = swTotal.Elapsed.TotalMilliseconds;
                            Logger.Warn("GFN OCR: no tooltip detected near " + cursor + " (" + ocrRes.SkipReason + ") | " + timings.ToLogSummary());
                            string ocrKey = _hkOcr != null ? _hkOcr.Display : "F2";
                            SetFeedbackAndRedraw(UiText.T(
                                "Tooltip not found near cursor - hover over an item and press " + ocrKey,
                                "Тултип не найден рядом с курсором — наведи прямо на предмет и нажми " + ocrKey));
                            if (recordDebug && _debugBridge != null) {
                                rawClone = new Bitmap(frameBmp);
                                var rec = BuildDebugRecord("GFN_OCR", "NO_TOOLTIP", ocrRes.SkipReason, sw, sh, cursor, isLeftPanel,
                                    activeGrid != null ? activeGrid.Name : "OutsideGrid", _useQuadStash, greenDetected,
                                    startCol, startRow, spanW, spanH, itemRect, cellRect, ocrRes, null, null, timings);
                                rec = _debugBridge.RecordCapture(rec, rawClone, ocrTrace, greenTrace);
                                rawClone = null; ocrTrace = null;
                                if (debugTcs != null) debugTcs.TrySetResult(rec);
                            } else if (debugTcs != null) {
                                debugTcs.TrySetResult(null);
                            }
                            return;
                        }

                        swBg.Restart();
                        var parsed = (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0)
                            ? ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity)
                            : ItemParser.Parse(ocrRes.Lines, ocrRes.DetectedRarity);
                        timings.ParseMs = swBg.Elapsed.TotalMilliseconds;

                        Logger.Debug(string.Format("GFN OCR {0}ms box={1} rarity={2} cat={3} bodyOk={4} runes={5} ench={6} flags=[Des={7},Crft={8},Frac={9},CoW={10}] lines=[{11}]",
                            ocrRes.ElapsedMs, ocrRes.TooltipBoxScreen, parsed.Rarity,
                            parsed.Category ?? "NONE", parsed.HasItemBodyIndicators,
                            parsed.RuneLines.Count, parsed.EnchantLines.Count,
                            parsed.HasDesecratedMod, parsed.HasCraftedMod, parsed.HasFracturedMod, parsed.HasForgemarkedMod,
                            string.Join(" | ", ocrRes.Lines.ToArray())));

                        if (string.IsNullOrEmpty(parsed.Category) || !parsed.HasItemBodyIndicators) {
                            timings.TotalMs = swTotal.Elapsed.TotalMilliseconds;
                            Logger.Warn("GFN OCR rejected non-item tooltip at " + cursor + " | " + timings.ToLogSummary());
                            string sample = ocrRes.Lines.Count > 0 ? ocrRes.Lines[0] : UiText.T("empty", "пусто");
                            SetFeedbackAndRedraw(UiText.T(
                                "Could not recognize item ('" + sample + "') - see log for details",
                                "Не удалось распознать предмет ('" + sample + "') — подробности в логе"));
                            if (recordDebug && _debugBridge != null) {
                                rawClone = new Bitmap(frameBmp);
                                var rec = BuildDebugRecord("GFN_OCR", "REJECTED_NON_ITEM", "Category=" + (parsed.Category ?? "NONE") + " bodyOk=" + parsed.HasItemBodyIndicators,
                                    sw, sh, cursor, isLeftPanel, activeGrid != null ? activeGrid.Name : "OutsideGrid", _useQuadStash, greenDetected,
                                    startCol, startRow, spanW, spanH, itemRect, cellRect, ocrRes, parsed, null, timings);
                                rec = _debugBridge.RecordCapture(rec, rawClone, ocrTrace, greenTrace);
                                rawClone = null; ocrTrace = null;
                                if (debugTcs != null) debugTcs.TrySetResult(rec);
                            } else if (debugTcs != null) {
                                debugTcs.TrySetResult(null);
                            }
                            return;
                        }

                        if (activeGrid != null) {
                            if (greenDetected) {
                                // Cross-check Stash 12x12 vs 24x24 with parsed category (resolves 100%-full stash tabs!)
                                if (isLeftPanel) {
                                    bool refinedQuad = _useQuadStash;
                                    OcrEngineWrapper.RefineStashGridWithCategory(parsed.Category, ref refinedQuad, ref startCol, ref startRow, ref spanW, ref spanH);
                                    if (refinedQuad != _useQuadStash) {
                                        _useQuadStash = refinedQuad;
                                        activeGrid = _useQuadStash ? _config.StashQuad : _config.StashNormal;
                                        Logger.Info("Category cross-check refined Stash grid -> " + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
                                        ClearStashResultsLocked();
                                    }
                                }
                                parsed.SlotWidth = spanW;
                                parsed.SlotHeight = spanH;
                            } else {
                                spanW = parsed.SlotWidth;
                                spanH = parsed.SlotHeight;
                                if (spanW > 1 || spanH > 1) {
                                    _gridHelper.EstimateMultiSlotPlacement(
                                        frameBmp, activeGrid, rw, rh, startCol, startRow,
                                        spanW, spanH, ocrRes.TooltipBoxScreen,
                                        out startCol, out startRow);
                                }
                                itemRect = activeGrid.GetMultiCellRect(startCol, startRow, spanW, spanH, sw, sh, rw, rh);
                            }
                        } else if (!greenDetected) {
                            itemRect = Rectangle.Empty;
                        }

                        swBg.Restart();
                        string gridName = activeGrid != null ? activeGrid.Name : (greenDetected ? "FreeSlot" : "OutsideGrid");
                        var eval = ItemParser.EvaluateItem(
                            parsed, _rules, _config, _tradeService, _statMatrix,
                            gridName, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, itemRect, _buildProfile);
                        timings.EvalMs = swBg.Elapsed.TotalMilliseconds;
                        timings.TotalMs = swTotal.Elapsed.TotalMilliseconds;
                        eval.Timings = timings;

                        _lastSourceMode = "GFN OCR";
                        string buildLog = (eval.BuildFit != null && eval.BuildFit.Enabled)
                            ? string.Format(" | Build={0}({1:0})", eval.BuildFit.Grade, eval.BuildFit.Score)
                            : "";
                        Logger.Info(string.Format("GFN OCR EVAL {0}({1},{2} {3}x{4}) '{5}' / '{6}' [{7} {8} iLvl={9} req={10} {11}P/{12}S gT1={13} gT2={14} roll={15:0}% pdps={16}] -> {17} ({18}){19} | {20}",
                            gridName, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                            parsed.Title, parsed.BaseType, parsed.Rarity, parsed.Category,
                            parsed.ItemLevel.HasValue ? parsed.ItemLevel.Value.ToString() : "-",
                            parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                            parsed.PrefixCount, parsed.SuffixCount, parsed.GameTier1Count, parsed.GameTier2Count,
                            parsed.AvgRollPercentile, parsed.PhysicalDpsQ20,
                            eval.Verdict, eval.Reason, buildLog, timings.ToLogSummary()));

                        PruneStaleHighlights(frameBmp, ocrRes.TooltipBoxScreen, itemRect);

                        StoreAndRedraw(eval, activeGrid != null);
                        if (autoPriceCheckAfter) {
                            ExecuteSmartPriceCheckOnEval(eval, openTradeAfter);
                        }

                        // Save live debug snapshot AFTER overlay UI redraw so user sees ZERO added latency!
                        if (recordDebug && _debugBridge != null) {
                            rawClone = new Bitmap(frameBmp);
                            var rec = BuildDebugRecord("GFN_OCR", "OK", eval.Reason, sw, sh, cursor, isLeftPanel,
                                gridName, _useQuadStash, greenDetected, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                                itemRect, cellRect, ocrRes, parsed, eval, timings);
                            rec = _debugBridge.RecordCapture(rec, rawClone, ocrTrace, greenTrace);
                            rawClone = null; ocrTrace = null;
                            if (debugTcs != null) debugTcs.TrySetResult(rec);
                        } else if (debugTcs != null) {
                            debugTcs.TrySetResult(null);
                        }
                    }
                } catch (Exception ex) {
                    Logger.Error("GFN OCR eval error: " + ex);
                    if (debugTcs != null) debugTcs.TrySetResult(null);
                } finally {
                    if (rawClone != null) { try { rawClone.Dispose(); } catch { } }
                    if (ocrTrace != null) { try { ocrTrace.Dispose(); } catch { } }
                    _gfnOcrBusy = false;
                }
            });
        }

        private static DebugCaptureRecord BuildDebugRecord(
            string source, string status, string message,
            int sw, int sh, Point cursor, bool isLeftPanel,
            string gridName, bool useQuad, bool greenDetected,
            int col, int row, int spanW, int spanH,
            Rectangle itemRect, Rectangle cellRect,
            TooltipOcrResult ocrRes, ParsedItem parsed, CellEvalResult eval, OcrStageTimings timings) {

            var rec = new DebugCaptureRecord {
                Source = source,
                Status = status,
                Message = message,
                ScreenW = sw,
                ScreenH = sh,
                CursorX = cursor.X,
                CursorY = cursor.Y,
                IsLeftPanel = isLeftPanel,
                GridName = gridName,
                UseQuadStash = useQuad,
                GreenDetected = greenDetected,
                Col = col,
                Row = row,
                SpanW = spanW,
                SpanH = spanH,
                ItemRect = DebugBridge.FormatRect(itemRect),
                CellRect = DebugBridge.FormatRect(cellRect),
                Parsed = DebugBridge.BuildParsedDict(parsed),
                Evaluation = DebugBridge.BuildEvalDict(eval),
                Timings = DebugBridge.BuildTimingsDict(timings)
            };
            if (ocrRes != null) {
                rec.TooltipBox = DebugBridge.FormatRect(ocrRes.TooltipBoxScreen);
                rec.DetectedRarity = ocrRes.DetectedRarity.ToString();
                rec.FlavorTrimmed = ocrRes.FlavorTrimmed;
                rec.TrimmedPixelsY = ocrRes.TrimmedPixelsY;
                if (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0) {
                    foreach (var li in ocrRes.LineInfos) {
                        rec.OcrLines.Add(new Dictionary<string, object> {
                            { "text", li.Text },
                            { "textColor", li.TextColor.ToString() },
                            { "badgeColor", li.BadgeColor.ToString() },
                            { "centerY", li.CenterY }
                        });
                    }
                } else if (ocrRes.Lines != null) {
                    foreach (var l in ocrRes.Lines) {
                        rec.OcrLines.Add(new Dictionary<string, object> { { "text", l } });
                    }
                }
            }
            return rec;
        }

        // === IDebugHost implementation for real-time MCP debugging ===
        public Dictionary<string, object> GetLiveStateSnapshot() {
            var highlights = new List<Dictionary<string, object>>();
            string lastFb;
            CellEvalResult lastEv;
            lock (_lock) {
                lastFb = _lastFeedback;
                lastEv = _lastEval;
                foreach (var r in _uniqueResults) {
                    highlights.Add(new Dictionary<string, object> {
                        { "grid", r.GridName },
                        { "col", r.Col },
                        { "row", r.Row },
                        { "spanW", r.SpanCols },
                        { "spanH", r.SpanRows },
                        { "verdict", r.Verdict.ToString() },
                        { "tag", r.ShortSlotTag },
                        { "title", r.Item != null ? r.Item.Title : null },
                        { "priceBig", r.PriceBig }
                    });
                }
            }
            var rulesSummary = new List<Dictionary<string, object>>();
            foreach (var r in _rules) {
                rulesSummary.Add(new Dictionary<string, object> {
                    { "name", r.Name },
                    { "league", r.League },
                    { "category", r.CategoryOption },
                    { "filters", r.Filters.Count },
                    { "snapshot", r.Snapshot != null ? r.Snapshot.ToShortSummary() : "none" }
                });
            }
            return new Dictionary<string, object> {
                { "overlayVisible", _overlayVisible },
                { "useQuadStash", _useQuadStash },
                { "manualStashOverride", _manualStashOverride },
                { "gfnOcrBusy", _gfnOcrBusy },
                { "sourceMode", _lastSourceMode },
                { "statusMessage", _statusMessage },
                { "lastFeedback", lastFb },
                { "screen", new Dictionary<string, object> { { "width", this.Width }, { "height", this.Height } } },
                { "matrix", _statMatrix != null ? new Dictionary<string, object> {
                    { "league", _statMatrix.League },
                    { "patch", _statMatrix.Patch },
                    { "updatedAt", _statMatrix.UpdatedAt },
                    { "entries", _statMatrix.Entries.Count },
                    { "deadPatterns", _statMatrix.DeadModPatterns.Count }
                } : null },
                { "tradeApiCooldownSec", _tradeService.GetSearchCooldownSeconds() },
                { "uniqueCatalogCount", _tradeService.UniqueCatalogCount },
                { "currencyRates", _tradeService.CurrentRates != null ? _tradeService.CurrentRates.ToShortSummary() : null },
                { "activeHighlightsCount", highlights.Count },
                { "activeHighlights", highlights },
                { "lastEval", DebugBridge.BuildEvalDict(lastEv) },
                { "rules", rulesSummary }
            };
        }

        public DebugCaptureRecord TriggerLiveCaptureNow(bool holdAlt) {
            POINT pt;
            Point cur = GetCursorPos(out pt) ? new Point(pt.X, pt.Y) : Point.Empty;
            var tcs = new TaskCompletionSource<DebugCaptureRecord>();
            try {
                this.BeginInvoke((Action)(() => RunSingleShotGfnOcr(cur, holdAlt, tcs)));
            } catch {
                return null;
            }
            if (tcs.Task.Wait(15000)) return tcs.Task.Result;
            return null;
        }

        public DebugCaptureRecord ReplayFromFile(string imagePath, int cursorX, int cursorY, bool? forceLeftPanel) {
            var swTotal = System.Diagnostics.Stopwatch.StartNew();
            var timings = new OcrStageTimings();
            var ocrTrace = new OcrDebugTrace();
            var greenTrace = new GreenHoverDebugTrace();

            using (var rawBmp = new Bitmap(imagePath)) {
                var bmp = new Bitmap(rawBmp.Width, rawBmp.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(rawBmp, 0, 0);

                int sw = bmp.Width, sh = bmp.Height;
                int rw = _config.ReferenceResolution.Width, rh = _config.ReferenceResolution.Height;
                var cursor = new Point(cursorX, cursorY);
                bool isLeftPanel = forceLeftPanel.HasValue ? forceLeftPanel.Value : (cursor.X < sw / 2);

                var swBg = System.Diagnostics.Stopwatch.StartNew();
                GridConfig activeGrid = null;
                int startCol = -1, startRow = -1, spanW = 1, spanH = 1;
                Rectangle itemRect = Rectangle.Empty;
                Rectangle cellRect = new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                bool greenDetected = false;
                bool usedQuad = _useQuadStash;

                Rectangle invBounds = _config.Inventory != null && _config.Inventory.Enabled
                    ? _config.Inventory.GetScaledBounds(sw, sh, rw, rh) : Rectangle.Empty;
                Rectangle stashBounds = _config.StashQuad != null
                    ? _config.StashQuad.GetScaledBounds(sw, sh, rw, rh) : Rectangle.Empty;

                if (!invBounds.IsEmpty && invBounds.Contains(cursor)) {
                    activeGrid = _config.Inventory;
                    isLeftPanel = false;
                    bool dummyQ;
                    greenDetected = _gridHelper.TryDetectGreenHoverBox(bmp, _config.Inventory, rw, rh, cursor, false, null,
                        out startCol, out startRow, out spanW, out spanH, out itemRect, out dummyQ, greenTrace);
                    if (greenDetected) cellRect = itemRect;
                    else { Rectangle tmp; if (_config.Inventory.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmp)) cellRect = tmp; }
                } else if (!stashBounds.IsEmpty && stashBounds.Contains(cursor)) {
                    isLeftPanel = true;
                    Rectangle freeRect;
                    bool freeFound = _gridHelper.TryDetectFreeGreenHoverBox(bmp, cursor, out freeRect);
                    bool? detQ = _gridHelper.DetectStashIsQuad(bmp, _config.StashQuad, rw, rh);
                    bool infQ;
                    greenDetected = _gridHelper.TryDetectGreenHoverBox(bmp, _config.StashQuad, rw, rh, cursor, true, detQ,
                        out startCol, out startRow, out spanW, out spanH, out itemRect, out infQ, greenTrace);
                    bool useFreeOverStash = freeFound && (
                        !greenDetected ||
                        freeRect.Bottom > stashBounds.Bottom + 4 ||
                        Math.Abs(freeRect.Top - itemRect.Top) > 8 ||
                        Math.Abs(freeRect.Bottom - itemRect.Bottom) > 8);
                    if (useFreeOverStash) {
                        activeGrid = null;
                        greenDetected = true;
                        itemRect = freeRect;
                        cellRect = freeRect;
                        startCol = -1; startRow = -1;
                    } else if (greenDetected) {
                        usedQuad = infQ;
                        activeGrid = usedQuad ? _config.StashQuad : _config.StashNormal;
                        cellRect = itemRect;
                    } else {
                        usedQuad = detQ.HasValue ? detQ.Value : true;
                        activeGrid = usedQuad ? _config.StashQuad : _config.StashNormal;
                        Rectangle tmp;
                        if (activeGrid.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmp)) cellRect = tmp;
                    }
                } else {
                    Rectangle freeRect;
                    if (_gridHelper.TryDetectFreeGreenHoverBox(bmp, cursor, out freeRect)) {
                        greenDetected = true;
                        itemRect = freeRect;
                        cellRect = freeRect;
                    }
                }
                timings.GridDetectMs = swBg.Elapsed.TotalMilliseconds;

                var ocrRes = _gridHelper.RecognizeFromFullBitmap(bmp, cellRect, isLeftPanel, null, true, ocrTrace);
                timings.TooltipBoxMs = ocrRes.TooltipBoxMs;
                timings.PreCropMs = ocrRes.PreCropMs;
                timings.UpscaleMs = ocrRes.UpscaleMs;
                timings.WinRtOcrMs = ocrRes.WinRtOcrMs;
                timings.ColorTagMs = ocrRes.ColorTagMs;

                ParsedItem parsed = null;
                CellEvalResult eval = null;
                string status = "OK";
                string msg = null;

                if (!ocrRes.HasTooltip) {
                    status = "NO_TOOLTIP";
                    msg = ocrRes.SkipReason;
                } else {
                    swBg.Restart();
                    parsed = (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0)
                        ? ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity)
                        : ItemParser.Parse(ocrRes.Lines, ocrRes.DetectedRarity);
                    timings.ParseMs = swBg.Elapsed.TotalMilliseconds;

                    if (string.IsNullOrEmpty(parsed.Category) || !parsed.HasItemBodyIndicators) {
                        status = "REJECTED_NON_ITEM";
                        msg = "Category=" + (parsed.Category ?? "NONE") + " bodyOk=" + parsed.HasItemBodyIndicators;
                    } else {
                        if (activeGrid != null && greenDetected && isLeftPanel) {
                            OcrEngineWrapper.RefineStashGridWithCategory(parsed.Category, ref usedQuad, ref startCol, ref startRow, ref spanW, ref spanH);
                            activeGrid = usedQuad ? _config.StashQuad : _config.StashNormal;
                            parsed.SlotWidth = spanW;
                            parsed.SlotHeight = spanH;
                        }
                        swBg.Restart();
                        // Offline eval (null tradeService) for fast deterministic replay
                        eval = ItemParser.EvaluateItem(parsed, _rules, _config, null, _statMatrix,
                            activeGrid != null ? activeGrid.Name : "OutsideGrid", startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, itemRect, _buildProfile);
                        timings.EvalMs = swBg.Elapsed.TotalMilliseconds;
                        msg = eval.Reason;
                    }
                }

                timings.TotalMs = swTotal.Elapsed.TotalMilliseconds;
                var rec = BuildDebugRecord("REPLAY", status, msg, sw, sh, cursor, isLeftPanel,
                    activeGrid != null ? activeGrid.Name : "OutsideGrid", usedQuad, greenDetected,
                    startCol, startRow, spanW, spanH, itemRect, cellRect, ocrRes, parsed, eval, timings);

                if (_debugBridge != null) {
                    return _debugBridge.RecordCapture(rec, bmp, ocrTrace, greenTrace);
                }
                bmp.Dispose();
                ocrTrace.Dispose();
                return rec;
            }
        }

        public Dictionary<string, object> EvaluateTextOrClipboard(string clipboardText, List<string> ocrLines, string headerRarity) {
            ParsedItem parsed;
            if (!string.IsNullOrEmpty(clipboardText)) {
                parsed = ClipboardItemParser.ParseClipboardText(clipboardText);
            } else {
                ItemRarity hdr = ItemRarity.Rare;
                try { if (!string.IsNullOrEmpty(headerRarity)) hdr = (ItemRarity)Enum.Parse(typeof(ItemRarity), headerRarity, true); } catch { }
                parsed = ItemParser.Parse(ocrLines ?? new List<string>(), hdr);
            }
            var eval = ItemParser.EvaluateItem(parsed, _rules, _config, null, _statMatrix, "DebugEval", 0, 0, parsed.SlotWidth, parsed.SlotHeight, Rectangle.Empty, _buildProfile);
            return new Dictionary<string, object> {
                { "parsed", DebugBridge.BuildParsedDict(parsed) },
                { "evaluation", DebugBridge.BuildEvalDict(eval) }
            };
        }

        public Dictionary<string, object> ReloadConfigAndMatrix() {
            string cfgPath = System.IO.Path.Combine(_baseDir, "config.json");
            string matPath = System.IO.Path.Combine(_baseDir, "stat_matrix.json");
            string bpPath = System.IO.Path.Combine(_baseDir, "build_profile.json");
            AppConfig newCfg = Program.LoadConfig(cfgPath);
            StatMatrix newMat = StatMatrix.Load(matPath);
            BuildProfile newBp = BuildProfile.Load(bpPath);
            var newRules = new List<DecodedTradeRule>();
            foreach (var rCfg in newCfg.Rules) {
                newRules.Add(_tradeService.DecodeTradeRule(rCfg));
            }
            _config = newCfg;
            UiText.SetLanguage(_config.GameLanguage);
            _statMatrix = newMat;
            _buildProfile = newBp;
            _rules = newRules;
            Logger.Info(string.Format("DebugBridge hot-reloaded config, StatMatrix ({0} entries) & BuildProfile ('{1}', enabled={2})",
                newMat.Entries.Count, newBp.Name, newBp.Enabled));
            try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
            return new Dictionary<string, object> {
                { "entries", newMat.Entries.Count },
                { "league", newMat.League },
                { "patch", newMat.Patch },
                { "updatedAt", newMat.UpdatedAt },
                { "buildProfile", newBp.Name },
                { "buildProfileEnabled", newBp.Enabled },
                { "rulesCount", newRules.Count }
            };
        }

        public void ClearHighlightsRemote() {
            lock (_lock) {
                _cellMap.Clear();
                _uniqueResults.Clear();
                _lastEval = null;
                _lastFeedback = null;
            }
            _manualStashOverride = false;
            _lastClipHash = null;
            try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
        }

        private void StoreAndRedraw(CellEvalResult eval, bool hasGridCell) {
            lock (_lock) {
                _lastEval = eval;
                _lastFeedback = null;
                if ((hasGridCell || !eval.CellRect.IsEmpty) && eval.Verdict != EvalVerdict.None) {
                    var toRemove = new HashSet<CellEvalResult>();
                    if (hasGridCell) {
                        for (int dc = 0; dc < eval.SpanCols; dc++) {
                            for (int dr = 0; dr < eval.SpanRows; dr++) {
                                string k = eval.GridName + ":" + (eval.Col + dc) + "," + (eval.Row + dr);
                                if (_cellMap.ContainsKey(k)) toRemove.Add(_cellMap[k]);
                            }
                        }
                    }
                    // Also deduplicate any overlapping FreeSlot / same-rect highlight (e.g. Merchant / Equipped re-scan)
                    if (!eval.CellRect.IsEmpty) {
                        double evalArea = Math.Max(1.0, (double)eval.CellRect.Width * eval.CellRect.Height);
                        foreach (var old in _uniqueResults) {
                            if (old.CellRect.IsEmpty) continue;
                            Rectangle inter = Rectangle.Intersect(old.CellRect, eval.CellRect);
                            if (!inter.IsEmpty) {
                                double interArea = (double)inter.Width * inter.Height;
                                double oldArea = Math.Max(1.0, (double)old.CellRect.Width * old.CellRect.Height);
                                if (interArea / Math.Min(evalArea, oldArea) >= 0.35) {
                                    toRemove.Add(old);
                                }
                            }
                        }
                    }
                    foreach (var old in toRemove) {
                        _uniqueResults.Remove(old);
                        UnregisterCellsLocked(old);
                    }
                    _uniqueResults.Add(eval);
                    if (hasGridCell) RegisterCellsLocked(eval);
                }
            }
            try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
        }

        private void OnClipboardUpdated() {
            if (!_overlayVisible) return;

            string text = null;
            for (int attempt = 0; attempt < 3; attempt++) {
                try {
                    if (Clipboard.ContainsText()) {
                        text = Clipboard.GetText();
                    }
                    break;
                } catch {
                    Thread.Sleep(15);
                }
            }

            if (!ClipboardItemParser.LooksLikePoeItem(text)) {
                return;
            }

            // Mark current Alt+D trigger as handled by clipboard so GFN OCR fallback doesn't fire!
            _handledSeq = _triggerSeq;
            _lastSourceMode = "CLIPBOARD";

            Point cursor;
            DateTime now = DateTime.UtcNow;
            if ((now - _pendingTriggerUtc).TotalMilliseconds < 500 && !_pendingCursor.IsEmpty) {
                cursor = _pendingCursor;
            } else {
                POINT pt;
                GetCursorPos(out pt);
                cursor = new Point(pt.X, pt.Y);
            }

            // Debounce duplicate WM_CLIPBOARDUPDATE notifications fired by Windows for the same copy
            bool sameSpot = !_lastClipCursor.IsEmpty &&
                            Math.Abs(cursor.X - _lastClipCursor.X) <= 24 &&
                            Math.Abs(cursor.Y - _lastClipCursor.Y) <= 24;
            double minClipMs = sameSpot ? 600.0 : 250.0;
            if (text == _lastClipHash && (now - _lastClipProcessedUtc).TotalMilliseconds < minClipMs) {
                return;
            }
            _lastClipHash = text;
            _lastClipProcessedUtc = now;
            _lastClipCursor = cursor;

            int sw = this.Width;
            int sh = this.Height;
            int rw = _config.ReferenceResolution.Width;
            int rh = _config.ReferenceResolution.Height;

            Task.Run(() => {
                try {
                    var parsed = ClipboardItemParser.ParseClipboardText(text);
                    if (string.IsNullOrEmpty(parsed.Category)) {
                        Logger.Warn("Clipboard item had unrecognized Item Class. First line: " + (parsed.RawLines.Count > 0 ? parsed.RawLines[0] : ""));
                        return;
                    }

                    // Determine exact item bounds directly from PoE2's green hover backdrop (NO overlay hiding / ZERO flicker!)
                    GridConfig activeGrid = null;
                    int startCol = -1, startRow = -1, spanW = parsed.SlotWidth, spanH = parsed.SlotHeight;
                    Rectangle itemRect = Rectangle.Empty;

                    Rectangle invBounds = _config.Inventory != null && _config.Inventory.Enabled
                        ? _config.Inventory.GetScaledBounds(sw, sh, rw, rh)
                        : Rectangle.Empty;
                    Rectangle stashBounds = _config.StashQuad != null
                        ? _config.StashQuad.GetScaledBounds(sw, sh, rw, rh)
                        : Rectangle.Empty;

                    bool inInv = !invBounds.IsEmpty && invBounds.Contains(cursor);
                    bool inStash = !inInv && !stashBounds.IsEmpty && stashBounds.Contains(cursor);
                    bool freeGreen = false;
                    using (var snapBmp = _gridHelper.CaptureFullScreen(sw, sh)) {
                        if (inInv) {
                            activeGrid = _config.Inventory;
                            bool dummyQuad;
                            if (_gridHelper.TryDetectGreenHoverBox(snapBmp, _config.Inventory, rw, rh, cursor, false, null,
                                out startCol, out startRow, out spanW, out spanH, out itemRect, out dummyQuad)) {
                                parsed.SlotWidth = spanW;
                                parsed.SlotHeight = spanH;
                            } else {
                                Rectangle tmpCell;
                                _config.Inventory.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmpCell);
                                if (parsed.SlotWidth > 1 || parsed.SlotHeight > 1) {
                                    _gridHelper.EstimateMultiSlotPlacement(snapBmp, activeGrid, rw, rh, startCol, startRow,
                                        parsed.SlotWidth, parsed.SlotHeight, Rectangle.Empty, out startCol, out startRow);
                                }
                                itemRect = activeGrid.GetMultiCellRect(startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, sw, sh, rw, rh);
                            }
                        } else if (inStash) {
                            Rectangle freeRect;
                            bool freeFound = _gridHelper.TryDetectFreeGreenHoverBox(snapBmp, cursor, out freeRect);
                            bool? isQuad = (_config.Overlay != null && _config.Overlay.AutoDetectStashGrid)
                                ? _gridHelper.DetectStashIsQuad(snapBmp, _config.StashQuad, rw, rh)
                                : (bool?)_useQuadStash;
                            bool inferredQuad;
                            bool stashGreen = _gridHelper.TryDetectGreenHoverBox(snapBmp, _config.StashQuad, rw, rh, cursor, true, isQuad,
                                out startCol, out startRow, out spanW, out spanH, out itemRect, out inferredQuad);

                            bool useFreeOverStash = freeFound && (
                                !stashGreen ||
                                freeRect.Bottom > stashBounds.Bottom + 4 ||
                                Math.Abs(freeRect.Top - itemRect.Top) > 8 ||
                                Math.Abs(freeRect.Bottom - itemRect.Bottom) > 8);

                            if (useFreeOverStash) {
                                activeGrid = null;
                                itemRect = freeRect;
                                freeGreen = true;
                                startCol = -1; startRow = -1;
                            } else if (stashGreen) {
                                // Cross-check Stash 12x12 vs 24x24 using parsed category so 1x1 Rings on Normal 12x12 NEVER flip to Quad 2x2!
                                OcrEngineWrapper.RefineStashGridWithCategory(parsed.Category, ref inferredQuad, ref startCol, ref startRow, ref spanW, ref spanH);
                                if (inferredQuad != _useQuadStash) {
                                    _useQuadStash = inferredQuad;
                                    Logger.Info("Green hover auto-detected Stash grid -> " + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
                                    ClearStashResultsLocked();
                                }
                                activeGrid = _useQuadStash ? _config.StashQuad : _config.StashNormal;
                                parsed.SlotWidth = spanW;
                                parsed.SlotHeight = spanH;
                            } else {
                                if (!_manualStashOverride && isQuad.HasValue && isQuad.Value != _useQuadStash) {
                                    _useQuadStash = isQuad.Value;
                                    Logger.Info("Auto-detected Stash grid -> " + (_useQuadStash ? "Quad 24x24" : "Normal 12x12"));
                                    ClearStashResultsLocked();
                                }
                                activeGrid = _useQuadStash ? _config.StashQuad : _config.StashNormal;
                                Rectangle tmpCell;
                                activeGrid.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmpCell);
                                if (parsed.SlotWidth > 1 || parsed.SlotHeight > 1) {
                                    _gridHelper.EstimateMultiSlotPlacement(snapBmp, activeGrid, rw, rh, startCol, startRow,
                                        parsed.SlotWidth, parsed.SlotHeight, Rectangle.Empty, out startCol, out startRow);
                                }
                                itemRect = activeGrid.GetMultiCellRect(startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, sw, sh, rw, rh);
                            }
                        } else {
                            // Anywhere on screen: Equipped gear slots, NPC Merchant shop, Trade window, Crafting bench!
                            Rectangle freeRect;
                            if (_gridHelper.TryDetectFreeGreenHoverBox(snapBmp, cursor, out freeRect)) {
                                itemRect = freeRect;
                                freeGreen = true;
                            }
                        }
                    }

                    string gridName = activeGrid != null ? activeGrid.Name : (freeGreen ? "FreeSlot" : "OutsideGrid");
                    var eval = ItemParser.EvaluateItem(
                        parsed, _rules, _config, _tradeService, _statMatrix,
                        gridName, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, itemRect, _buildProfile);

                    Logger.Info(string.Format("CLIPBOARD EVAL {0}({1},{2} {3}x{4}) '{5}' / '{6}' [{7} {8} iLvl={9} req={10} mods={11}] -> {12} ({13})",
                        gridName, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                        parsed.Title, parsed.BaseType, parsed.Rarity, parsed.Category,
                        parsed.ItemLevel.HasValue ? parsed.ItemLevel.Value.ToString() : "-",
                        parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                        parsed.ModLines.Count, eval.Verdict, eval.Reason));
                    Logger.Debug("  ParsedMods: [" + string.Join(" | ", parsed.ModLines.ToArray()) + "]");

                    StoreAndRedraw(eval, activeGrid != null);

                    if (_debugBridge != null && _debugBridge.IsListening) {
                        var clipRec = BuildDebugRecord("CLIPBOARD", "OK", eval.Reason, sw, sh, cursor, inStash,
                            gridName, _useQuadStash, !itemRect.IsEmpty, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                            itemRect, itemRect, null, parsed, eval, null);
                        _debugBridge.RecordCapture(clipRec, null, null, null);
                    }
                } catch (Exception ex) {
                    Logger.Error("Clipboard eval error: " + ex);
                }
            });
        }

        private void PruneStaleHighlights(Bitmap cleanFrame, Rectangle tooltipBox, Rectangle currentItemRect) {
            if (cleanFrame == null) return;
            lock (_lock) {
                if (_uniqueResults.Count == 0) return;
                var vanished = new List<CellEvalResult>();
                int vanishedStashCount = 0;
                foreach (var r in _uniqueResults) {
                    if (r.CellRect.IsEmpty) continue;
                    if (!currentItemRect.IsEmpty && r.CellRect.IntersectsWith(currentItemRect)) continue;
                    if (!tooltipBox.IsEmpty && r.CellRect.IntersectsWith(tooltipBox)) continue;
                    if (_gridHelper.IsRectEmptyBlack(cleanFrame, r.CellRect)) {
                        vanished.Add(r);
                        if (r.GridName != "Inventory") vanishedStashCount++;
                    }
                }
                if (vanishedStashCount >= 2) {
                    // User switched to a different Stash tab -> clear all old Stash highlights!
                    Logger.Info("Detected Stash tab change (" + vanishedStashCount + " old slots empty) -> auto-clearing stale Stash boxes");
                    var keep = new List<CellEvalResult>();
                    _cellMap.Clear();
                    foreach (var r in _uniqueResults) {
                        if (r.GridName == "Inventory" && !vanished.Contains(r)) {
                            keep.Add(r);
                            RegisterCellsLocked(r);
                        }
                    }
                    _uniqueResults.Clear();
                    _uniqueResults.AddRange(keep);
                } else if (vanished.Count > 0) {
                    foreach (var v in vanished) {
                        _uniqueResults.Remove(v);
                        UnregisterCellsLocked(v);
                    }
                }
            }
        }

        private void ClearStashResultsLocked() {
            lock (_lock) {
                var keep = new List<CellEvalResult>();
                _cellMap.Clear();
                foreach (var r in _uniqueResults) {
                    if (r.GridName == "Inventory") {
                        keep.Add(r);
                        RegisterCellsLocked(r);
                    }
                }
                _uniqueResults.Clear();
                _uniqueResults.AddRange(keep);
            }
        }

        private void RegisterCellsLocked(CellEvalResult eval) {
            for (int dc = 0; dc < eval.SpanCols; dc++) {
                for (int dr = 0; dr < eval.SpanRows; dr++) {
                    string k = eval.GridName + ":" + (eval.Col + dc) + "," + (eval.Row + dr);
                    _cellMap[k] = eval;
                }
            }
        }

        private void UnregisterCellsLocked(CellEvalResult eval) {
            for (int dc = 0; dc < eval.SpanCols; dc++) {
                for (int dr = 0; dr < eval.SpanRows; dr++) {
                    string k = eval.GridName + ":" + (eval.Col + dc) + "," + (eval.Row + dr);
                    if (_cellMap.ContainsKey(k) && _cellMap[k] == eval) {
                        _cellMap.Remove(k);
                    }
                }
            }
        }

        private void TriggerFreshSnapshotAsync() {
            if (_isRefreshingSnapshot) return;
            _isRefreshingSnapshot = true;
            _statusMessage = UiText.T("Updating rates...", "Обновление курсов...");
            this.Invalidate();

            Task.Run(() => {
                try {
                    _tradeService.EnsureUniqueCatalogLoaded();
                    string league = _rules.Count > 0 && !string.IsNullOrEmpty(_rules[0].League)
                        ? _rules[0].League
                        : (_statMatrix != null && !string.IsNullOrEmpty(_statMatrix.League) ? _statMatrix.League : "Conquerors of Wraeclast");
                    var rates = _tradeService.FetchLiveCurrencyRates(league, false);
                    Logger.Info("Live rates (" + league + "): " + rates.ToShortSummary());
                    foreach (var rule in _rules) {
                        var snap = _tradeService.FetchFreshPriceSnapshot(rule);
                        Logger.Info("Snapshot [" + rule.Name + "]: " + snap.ToShortSummary());
                    }
                    _lastSnapshotUtc = DateTime.UtcNow;
                    bool leagueMismatch = _statMatrix != null && !string.IsNullOrEmpty(_statMatrix.League) &&
                                          !string.Equals(_statMatrix.League, league, StringComparison.OrdinalIgnoreCase);
                    if (leagueMismatch) {
                        Logger.Warn(string.Format("StatMatrix league '{0}' (patch {1}) != active league '{2}' - update stat_matrix.json!",
                            _statMatrix.League, _statMatrix.Patch, league));
                    }
                    _statusMessage = string.Format("1 div = {0:0.#}c  •  1c = {1:0.#}ex{2}",
                        rates.ChaosPerDivine, rates.ExaltedPerChaos, leagueMismatch ? UiText.T("  •  ! matrix", "  •  ⚠ матрица") : "");
                } catch (Exception ex) {
                    _statusMessage = string.Format(UiText.T("1 div ≈ {0:0.#}c (offline)", "1 div ≈ {0:0.#}c (офлайн)"), _tradeService.CurrentRates.ChaosPerDivine);
                    Logger.Error("Snapshot refresh failed: " + ex);
                } finally {
                    _isRefreshingSnapshot = false;
                    try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
                }
            });
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if (_suppressDrawForCapture) {
                // Keep tiny 6x6 opaque anchor pixels in bottom corners so Windows 11 DWM stays in composition mode
                // and NEVER drops GeForce NOW into DirectFlip/MPO (prevents CopyFromScreen black frames!).
                using (var anchor = new SolidBrush(Color.FromArgb(255, 1, 1, 1))) {
                    e.Graphics.FillRectangle(anchor, Math.Max(0, this.Width - 6), Math.Max(0, this.Height - 6), 6, 6);
                    e.Graphics.FillRectangle(anchor, 0, Math.Max(0, this.Height - 6), 6, 6);
                }
                return;
            }
            if (!_overlayVisible) {
                DrawPausedPill(e.Graphics, this.Width, _hkToggle != null ? _hkToggle.Display : "Alt+Q");
                return;
            }
            List<CellEvalResult> snapshotResults;
            CellEvalResult last;
            string feedback;
            lock (_lock) {
                snapshotResults = new List<CellEvalResult>(_uniqueResults);
                last = _lastEval;
                feedback = _lastFeedback;
            }
            int cd = _tradeService != null ? _tradeService.GetSearchCooldownSeconds() : 0;
            _lastRenderedCooldownSec = cd;
            string rateChip = cd > 0
                ? string.Format(UiText.T("API wait {0}s", "API пауза {0}с"), cd)
                : _statusMessage;
            DrawOverlay(e.Graphics, this.Width, this.Height, _config, _useQuadStash, _overlayVisible, _lastSourceMode, rateChip, snapshotResults, last, feedback, cd > 0);
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius) {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color BlendOnDark(Color fg, double alpha) {
            // Premix over opaque dark card RGB(16, 20, 28) so WinForms TransparencyKey=Magenta NEVER leaks pink!
            int r = (int)Math.Round(16 + (fg.R - 16) * alpha);
            int g = (int)Math.Round(20 + (fg.G - 20) * alpha);
            int b = (int)Math.Round(28 + (fg.B - 28) * alpha);
            return Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, b)));
        }

        private static void DrawMiniLootGem(Graphics g, float cx, float cy, float r, Color gemColor) {
            PointF top = new PointF(cx, cy - r);
            PointF right = new PointF(cx + r * 0.82f, cy);
            PointF bottom = new PointF(cx, cy + r);
            PointF left = new PointF(cx - r * 0.82f, cy);
            PointF mid = new PointF(cx, cy);
            using (var ringPen = new Pen(Color.FromArgb(255, 214, 172, 82), 1.4f))
            using (var lightF = new SolidBrush(Color.FromArgb(255,
                Math.Min(255, gemColor.R + 70), Math.Min(255, gemColor.G + 40), Math.Min(255, gemColor.B + 40))))
            using (var mainF = new SolidBrush(gemColor))
            using (var darkF = new SolidBrush(Color.FromArgb(255,
                Math.Max(0, gemColor.R / 2), Math.Max(0, gemColor.G / 2), Math.Max(0, gemColor.B / 2)))) {
                g.DrawEllipse(ringPen, cx - r - 2.5f, cy - r - 2.5f, (r + 2.5f) * 2f, (r + 2.5f) * 2f);
                g.FillPolygon(lightF, new[] { top, mid, left });
                g.FillPolygon(mainF, new[] { top, right, mid });
                g.FillPolygon(mainF, new[] { left, mid, bottom });
                g.FillPolygon(darkF, new[] { right, bottom, mid });
            }
        }

        private static void DrawPausedPill(Graphics g, int screenW, string toggleKey = "Alt+Q") {
            // Outer shell uses SmoothingMode.None + 100% opaque colors so TransparencyKey=Magenta has ZERO pink halo!
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = 290, h = 30, x = (screenW - w) / 2, y = 6;
            using (var bg = new SolidBrush(Color.FromArgb(255, 14, 18, 26)))
            using (var border = new Pen(Color.FromArgb(255, 108, 88, 52), 1f))
            using (var topGold = new SolidBrush(Color.FromArgb(255, 206, 162, 74)))
            using (var titleFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var keyFont = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (var pillBg = new SolidBrush(Color.FromArgb(255, 30, 38, 52)))
            using (var pillPen = new Pen(Color.FromArgb(255, 130, 108, 66), 1f))
            using (var fg = new SolidBrush(Color.FromArgb(255, 204, 212, 224)))
            using (var keyFg = new SolidBrush(Color.FromArgb(255, 250, 214, 118))) {
                g.FillRectangle(bg, x, y, w, h);
                g.FillRectangle(topGold, x, y, w, 2);
                g.DrawRectangle(border, x, y, w, h);

                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawMiniLootGem(g, x + 16, y + h / 2f + 1, 6.5f, Color.FromArgb(255, 130, 146, 168));
                string pausedLbl = UiText.T("PoE2 Paused", "PoE2 Пауза");
                g.DrawString(pausedLbl, titleFont, fg, x + 30, y + 7);

                float kW = Math.Max(44f, g.MeasureString(toggleKey, keyFont).Width + 10f);
                float kX = x + 36 + g.MeasureString(pausedLbl, titleFont).Width;
                RectangleF kp = new RectangleF(kX, y + 6, kW, 18);
                using (var pp = CreateRoundedRect(kp, 4f)) {
                    g.FillPath(pillBg, pp);
                    g.DrawPath(pillPen, pp);
                }
                g.DrawString(toggleKey, keyFont, keyFg, kX + 5, y + 7);
                g.DrawString(UiText.T("Show", "Показать"), titleFont, fg, kp.Right + 6, y + 7);
            }
        }

        private static Color GetVerdictColor(EvalVerdict v) {
            if (v == EvalVerdict.SellNow) return Color.FromArgb(255, 16, 224, 128);
            if (v == EvalVerdict.Craft) return Color.FromArgb(255, 34, 211, 238);
            if (v == EvalVerdict.Check) return Color.FromArgb(255, 251, 191, 36);
            return Color.FromArgb(255, 224, 79, 86);
        }

        private static string GetVerdictLabel(EvalVerdict v) {
            if (v == EvalVerdict.SellNow) return UiText.T("SELL", "ПРОДАТЬ");
            if (v == EvalVerdict.Craft) return UiText.T("CRAFT", "КРАФТ");
            if (v == EvalVerdict.Check) return UiText.T("CHECK", "ПРОВЕРИТЬ");
            return UiText.T("JUNK", "МУСОР");
        }

        private static Color GetRarityColor(ItemRarity r) {
            if (r == ItemRarity.Unique) return Color.FromArgb(255, 235, 146, 76);
            if (r == ItemRarity.Rare) return Color.FromArgb(255, 255, 224, 122);
            if (r == ItemRarity.Magic) return Color.FromArgb(255, 142, 168, 255);
            return Color.FromArgb(255, 232, 236, 244);
        }

        private static string ShortenModLabel(string name) {
            if (string.IsNullOrEmpty(name)) return "";
            return name
                .Replace("Maximum Life", "Life")
                .Replace("Maximum Mana", "Mana")
                .Replace("Maximum Energy Shield", "ES")
                .Replace("All Elemental Resistances", "All Res")
                .Replace("Fire Resistance", "Fire Res")
                .Replace("Cold Resistance", "Cold Res")
                .Replace("Lightning Resistance", "Light Res")
                .Replace("Chaos Resistance", "Chaos Res")
                .Replace("Physical Damage %", "Phys %")
                .Replace("Flat Physical Weapon Damage", "Flat Phys")
                .Replace("Flat Cold Damage to Attacks", "Cold Atk")
                .Replace("Flat Fire Damage to Attacks", "Fire Atk")
                .Replace("Flat Lightning Damage to Attacks", "Light Atk")
                .Replace("Item Rarity %", "Rarity")
                .Replace("+Level of All Attack Skills", "+Atk Skills")
                .Replace("+Level of All Spell Skills", "+Spell Skills")
                .Replace("+Level of All Melee Skills", "+Melee Skills")
                .Replace("+Level of All Trap Skills", "+Trap Skills")
                .Replace("+Level of All Elemental Skills", "+Ele Skills")
                .Replace("+Level of All Skills", "+All Skills")
                .Replace("Elemental Damage with Attacks %", "Ele Atk%")
                .Replace("Elemental Damage %", "Ele Dmg%")
                .Replace("Lightning Damage %", "Light Dmg%")
                .Replace("Fire Damage %", "Fire Dmg%")
                .Replace("Cold Damage %", "Cold Dmg%")
                .Replace("Chaos Damage %", "Chaos Dmg%")
                .Replace("Bleeding Magnitude %", "Bleed%")
                .Replace("Shock Magnitude %", "Shock%")
                .Replace("Cooldown Recovery Rate %", "CDR%")
                .Replace("Physical Attack Mana Leech %", "Mana Leech")
                .Replace("Physical Attack Life Leech %", "Life Leech")
                .Replace("Energy Shield / Evasion / Armour %", "Def %")
                .Replace("+Charm Slots (Global)", "+Charms")
                .Replace("Has Charm Slots (Belt)", "Charms")
                .Replace("Movement Speed", "MS");
        }

        public static void DrawOverlay(
            Graphics g,
            int screenW,
            int screenH,
            AppConfig config,
            bool useQuadStash,
            bool active,
            string sourceMode,
            string statusMessage,
            List<CellEvalResult> results,
            CellEvalResult lastEval,
            string feedback = null,
            bool isApiCooldown = false) {

            // IMPORTANT: WinForms TransparencyKey=Magenta is binary color-key transparency.
            // Any alpha < 255 or AntiAlias drawn directly over Magenta mixes with pink (255,0,255) and renders solid magenta!
            // Therefore:
            //   - All shapes touching the transparent background use SmoothingMode.None and 100% opaque colors (A=255).
            //   - Slot highlights draw ONLY crisp opaque borders + opaque corner tag (NO translucent FillRectangle!).
            //   - SmoothingMode.AntiAlias is enabled ONLY for inner elements drawn on top of opaque dark cards.
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int rw = config.ReferenceResolution.Width;
            int rh = config.ReferenceResolution.Height;

            // 1. Clean screen (no fixed Stash/Inventory blue border boxes — overlay works freely on any slot!)

            // 2. Crisp opaque slot borders + opaque corner price/verdict tags (NEVER obscures item icons with magenta!)
            using (var badgeFont = new Font("Segoe UI", 8f, FontStyle.Bold)) {
                foreach (var r in results) {
                    if (r.CellRect.IsEmpty) continue;
                    Color accent = GetVerdictColor(r.Verdict);
                    bool isBuildUpgrade = (r.BuildFit != null && r.BuildFit.Enabled &&
                                          (r.BuildFit.Grade == BuildFitGrade.BiS || r.BuildFit.Grade == BuildFitGrade.Good));
                    Color buildViolet = Color.FromArgb(255, 192, 132, 252);
                    Color borderCol = (isBuildUpgrade && r.Verdict != EvalVerdict.SellNow)
                        ? buildViolet
                        : (r.Verdict == EvalVerdict.Junk ? Color.FromArgb(255, 165, 52, 58) : accent);
                    string tag = !string.IsNullOrEmpty(r.ShortSlotTag) ? r.ShortSlotTag : "";
                    if (isBuildUpgrade && r.Verdict == EvalVerdict.SellNow && !string.IsNullOrEmpty(tag)) {
                        tag = "★" + tag;
                    } else if (isBuildUpgrade && (r.Verdict == EvalVerdict.Check || r.Verdict == EvalVerdict.Junk)) {
                        tag = r.BuildFit.Grade == BuildFitGrade.BiS ? UiText.T("★BUILD", "★БИЛД") : UiText.T("BUILD", "БИЛД");
                    } else if (string.IsNullOrEmpty(tag)) {
                        if (r.Verdict == EvalVerdict.SellNow) tag = "SELL";
                        else if (r.Verdict == EvalVerdict.Craft) tag = "CRFT";
                        else if (r.Verdict == EvalVerdict.Check) tag = "CHK";
                    }

                    Rectangle rect = Rectangle.Inflate(r.CellRect, -1, -1);
                    float penW = (r.Verdict == EvalVerdict.SellNow || r.Verdict == EvalVerdict.Craft || isBuildUpgrade) ? 3f : 2f;
                    using (var pen = new Pen(borderCol, penW)) {
                        g.DrawRectangle(pen, rect);
                    }

                    if (!string.IsNullOrEmpty(tag) && rect.Width >= 22) {
                        SizeF sz = g.MeasureString(tag, badgeFont);
                        int bw = (int)Math.Min(rect.Width - 2, Math.Ceiling(sz.Width + 4));
                        int bh = (int)Math.Ceiling(sz.Height);
                        Rectangle bgRect = new Rectangle(rect.X + 1, rect.Y + 1, bw, bh);
                        using (var bg = new SolidBrush(Color.FromArgb(255, 14, 18, 26)))
                        using (var fg = new SolidBrush(isBuildUpgrade && r.Verdict != EvalVerdict.SellNow ? buildViolet : accent)) {
                            g.FillRectangle(bg, bgRect);
                            g.DrawString(tag, badgeFont, fg, rect.X + 3, rect.Y + 1);
                        }
                    }
                }
            }

            // 3. User-Friendly PoE2 Top HUD Bar (100% opaque dark obsidian + antique gold accent -> zero magenta halo!)
            int sellCnt = 0, craftCnt = 0, chkCnt = 0;
            if (results != null) {
                foreach (var r in results) {
                    if (r.Verdict == EvalVerdict.SellNow) sellCnt++;
                    else if (r.Verdict == EvalVerdict.Craft) craftCnt++;
                    else if (r.Verdict == EvalVerdict.Check) chkCnt++;
                }
            }

            int barH = 34;
            int barY = 6;
            using (var barBg = new SolidBrush(Color.FromArgb(255, 14, 18, 26)))
            using (var barBorder = new Pen(Color.FromArgb(255, 108, 88, 52), 1f))
            using (var topGold = new SolidBrush(Color.FromArgb(255, 212, 168, 67)))
            using (var sepPen = new Pen(Color.FromArgb(255, 42, 52, 68), 1f))
            using (var heroFont = new Font("Segoe UI", 8.6f, FontStyle.Bold))
            using (var keyFont = new Font("Segoe UI", 7.9f, FontStyle.Bold))
            using (var lblFont = new Font("Segoe UI", 8.3f, FontStyle.Regular))
            using (var rateFont = new Font("Segoe UI", 8.3f, FontStyle.Bold))
            using (var heroBg = new SolidBrush(Color.FromArgb(255, 14, 54, 42)))
            using (var heroPen = new Pen(Color.FromArgb(255, 24, 210, 134), 1.2f))
            using (var heroKeyBg = new SolidBrush(Color.FromArgb(255, 20, 184, 120)))
            using (var darkText = new SolidBrush(Color.FromArgb(255, 10, 16, 22)))
            using (var heroLblFg = new SolidBrush(Color.FromArgb(255, 186, 255, 226)))
            using (var pillBg = new SolidBrush(Color.FromArgb(255, 26, 33, 46)))
            using (var pillPen = new Pen(Color.FromArgb(255, 74, 92, 118), 1f))
            using (var exitPen = new Pen(Color.FromArgb(255, 130, 62, 68), 1f))
            using (var keyBrush = new SolidBrush(Color.FromArgb(255, 250, 214, 118)))
            using (var exitKeyBrush = new SolidBrush(Color.FromArgb(255, 244, 136, 142)))
            using (var lblBrush = new SolidBrush(Color.FromArgb(255, 208, 216, 230)))
            using (var rateBg = new SolidBrush(Color.FromArgb(255, 22, 30, 44)))
            using (var ratePen = new Pen(isApiCooldown ? Color.FromArgb(255, 214, 158, 38) : Color.FromArgb(255, 62, 98, 134), 1f)) {
                var hkCfg = (config != null && config.Hotkeys != null) ? config.Hotkeys : new HotkeyConfig();
                bool gfnMode = config == null || config.Overlay == null || config.Overlay.GfnOcrFallback;
                string heroKey = gfnMode
                    ? (string.IsNullOrEmpty(hkCfg.CheckItemOcr) ? "F2" : hkCfg.CheckItemOcr)
                    : (string.IsNullOrEmpty(hkCfg.CheckItemClipboard) ? "Alt+D" : hkCfg.CheckItemClipboard);
                string keyPrice = string.IsNullOrEmpty(hkCfg.SmartPriceCheck) ? "Alt+W" : hkCfg.SmartPriceCheck;
                string keyGrid = string.IsNullOrEmpty(hkCfg.ToggleStashGrid) ? "Alt+T" : hkCfg.ToggleStashGrid;
                string keyClear = string.IsNullOrEmpty(hkCfg.ClearHighlights) ? "Alt+C" : hkCfg.ClearHighlights;
                string keyHide = string.IsNullOrEmpty(hkCfg.ToggleScanAndRefresh) ? "Alt+Q" : hkCfg.ToggleScanAndRefresh;
                string keySet = string.IsNullOrEmpty(hkCfg.OpenSettings) ? "Alt+S" : hkCfg.OpenSettings;
                string keyExit = string.IsNullOrEmpty(hkCfg.Exit) ? "Alt+X" : hkCfg.Exit;

                string heroLabel = UiText.T("Eval", "Оценить");
                var hotkeys = new Tuple<string, string, bool, Color>[] {
                    Tuple.Create(keyPrice, UiText.T("Price", "Прайс"), false, Color.FromArgb(255, 250, 214, 118)),
                    Tuple.Create(keyGrid, useQuadStash ? "24×24" : "12×12", false, useQuadStash ? Color.FromArgb(255, 56, 216, 242) : Color.FromArgb(255, 250, 214, 118)),
                    Tuple.Create(keyClear, UiText.T("Clear", "Сброс"), false, Color.FromArgb(255, 208, 216, 230)),
                    Tuple.Create(keyHide, UiText.T("Hide", "Скрыть"), false, Color.FromArgb(255, 208, 216, 230)),
                    Tuple.Create(keySet, "⚙", false, Color.FromArgb(255, 160, 204, 242)),
                    Tuple.Create(keyExit, UiText.T("Exit", "Выход"), true, Color.FromArgb(255, 220, 154, 160))
                };

                float heroKeyW = Math.Max(24f, g.MeasureString(heroKey, keyFont).Width + 8f);
                float heroPillW = heroKeyW + g.MeasureString(heroLabel, heroFont).Width + 16f;
                float secondaryW = 0f;
                foreach (var hk in hotkeys) {
                    Font fUse = (hk.Item1 == keyGrid || hk.Item1 == keyPrice || hk.Item1 == keySet) ? heroFont : lblFont;
                    secondaryW += g.MeasureString(hk.Item1, keyFont).Width + 6f + 4f + g.MeasureString(hk.Item2, fUse).Width + 10f;
                }

                string rateText = !string.IsNullOrEmpty(statusMessage) ? statusMessage : "";
                float rateW = rateText.Length > 0 ? Math.Min(220f, g.MeasureString(rateText, rateFont).Width + 18f) : 0f;
                bool hasCounts = (sellCnt + craftCnt + chkCnt) > 0;
                float countsW = 0f;
                if (hasCounts) {
                    if (sellCnt > 0) countsW += 30f;
                    if (craftCnt > 0) countsW += 30f;
                    if (chkCnt > 0) countsW += 30f;
                    countsW += 14f;
                }

                // Dynamic auto-sized width with clean breathing room (fits comfortably on 1920x1080 and smaller screens!)
                int contentW = (int)Math.Ceiling(36 + heroPillW + 20 + secondaryW + countsW + (rateW > 0 ? rateW + 22 : 0) + 14);
                int barW = Math.Min(screenW - 24, Math.Max(780, contentW));
                int barX = (screenW - barW) / 2;

                // Sharp opaque outer shell on Magenta background
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(barBg, barX, barY, barW, barH);
                g.FillRectangle(topGold, barX, barY, barW, 2);
                g.DrawRectangle(barBorder, barX, barY, barW, barH);

                // Inner elements are safely over opaque dark obsidian -> enable AntiAlias cleanly!
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color gemCol = !string.IsNullOrEmpty(feedback)
                    ? Color.FromArgb(255, 34, 211, 238)
                    : (isApiCooldown ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 22, 224, 156));
                DrawMiniLootGem(g, barX + 18, barY + barH / 2f + 1, 7.5f, gemCol);

                float curX = barX + 36;
                float rowY = barY + 8;

                // Zone 1: Primary Hero Action Pill ([F2] or [Alt+D] Оценить)
                RectangleF heroPill = new RectangleF(curX, barY + 6, heroPillW, 22);
                using (var hp = CreateRoundedRect(heroPill, 5f)) {
                    g.FillPath(heroBg, hp);
                    g.DrawPath(heroPen, hp);
                }
                RectangleF f2Chip = new RectangleF(curX + 4, barY + 9, heroKeyW, 16);
                using (var f2p = CreateRoundedRect(f2Chip, 3f)) {
                    g.FillPath(heroKeyBg, f2p);
                }
                g.DrawString(heroKey, keyFont, darkText, curX + 7, barY + 9);
                g.DrawString(heroLabel, heroFont, heroLblFg, f2Chip.Right + 5, barY + 8);
                curX += heroPill.Width + 10;

                g.DrawLine(sepPen, curX, barY + 8, curX, barY + barH - 7);
                curX += 10;

                // Zone 2: Clean Grouped Secondary Hotkeys (PriceCheck / Grid / Clear / Hide / Settings / Exit)
                foreach (var hk in hotkeys) {
                    SizeF kSz = g.MeasureString(hk.Item1, keyFont);
                    RectangleF pill = new RectangleF(curX, rowY, kSz.Width + 6, 18);
                    using (var pp = CreateRoundedRect(pill, 4f)) {
                        g.FillPath(pillBg, pp);
                        g.DrawPath(hk.Item3 ? exitPen : pillPen, pp);
                    }
                    g.DrawString(hk.Item1, keyFont, hk.Item3 ? exitKeyBrush : keyBrush, curX + 3, rowY + 1);
                    curX += pill.Width + 4;

                    using (var lBr = new SolidBrush(hk.Item4)) {
                        Font fUse = (hk.Item1 == keyGrid || hk.Item1 == keyPrice || hk.Item1 == keySet) ? heroFont : lblFont;
                        g.DrawString(hk.Item2, fUse, lBr, curX, rowY + 1);
                        curX += g.MeasureString(hk.Item2, fUse).Width + 10;
                    }
                }

                // Optional Zone 2b: Compact Live Highlight Counters (Sell / Craft / Check dots)
                if (hasCounts && (barX + barW - rateW - 14) - curX >= countsW - 10) {
                    g.DrawLine(sepPen, curX - 3, barY + 8, curX - 3, barY + barH - 7);
                    curX += 6;
                    var counters = new Tuple<int, Color>[] {
                        Tuple.Create(sellCnt, GetVerdictColor(EvalVerdict.SellNow)),
                        Tuple.Create(craftCnt, GetVerdictColor(EvalVerdict.Craft)),
                        Tuple.Create(chkCnt, GetVerdictColor(EvalVerdict.Check))
                    };
                    foreach (var ct in counters) {
                        if (ct.Item1 <= 0) continue;
                        using (var db = new SolidBrush(ct.Item2)) {
                            g.FillEllipse(db, curX, rowY + 5, 7, 7);
                            g.DrawString(ct.Item1.ToString(), rateFont, db, curX + 9, rowY + 1);
                        }
                        curX += 28;
                    }
                }

                // Zone 3: Right-aligned Currency Rate / API Cooldown Pill
                if (rateW > 0) {
                    float availW = (barX + barW - 10) - curX;
                    float drawW = Math.Min(rateW, availW);
                    if (drawW > 64) {
                        float rx = (barX + barW - 8) - drawW;
                        RectangleF rp = new RectangleF(rx, barY + 6, drawW, 22);
                        using (var rpath = CreateRoundedRect(rp, 5f)) {
                            g.FillPath(rateBg, rpath);
                            g.DrawPath(ratePen, rpath);
                        }
                        Color rc = isApiCooldown ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 148, 218, 252);
                        using (var rb = new SolidBrush(rc)) {
                            var rFmt = new StringFormat {
                                Alignment = StringAlignment.Center,
                                LineAlignment = StringAlignment.Center,
                                Trimming = StringTrimming.EllipsisCharacter,
                                FormatFlags = StringFormatFlags.NoWrap
                            };
                            g.DrawString(rateText, rateFont, rb, rp, rFmt);
                        }
                    }
                }
            }

            // 4. Floating Result / Feedback Card (100% opaque dark slate outer shell -> zero magenta bleed!)
            if (!string.IsNullOrEmpty(feedback)) {
                int cardW = Math.Min(screenW - 24, 560);
                int cardH = 36;
                int cardX = (screenW - cardW) / 2;
                int cardY = barY + barH + 6;
                g.SmoothingMode = SmoothingMode.None;
                using (var cBg = new SolidBrush(Color.FromArgb(255, 16, 20, 28)))
                using (var cBorder = new Pen(Color.FromArgb(255, 34, 195, 224), 1.5f))
                using (var fFont = new Font("Segoe UI", 9f, FontStyle.Bold))
                using (var fBrush = new SolidBrush(Color.FromArgb(255, 252, 220, 120)))
                using (var sFmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
                    g.FillRectangle(cBg, cardX, cardY, cardW, cardH);
                    g.DrawRectangle(cBorder, cardX, cardY, cardW, cardH);
                    g.DrawString(feedback, fFont, fBrush, new RectangleF(cardX + 14, cardY + 9, cardW - 28, 20), sFmt);
                }
                return;
            }

            if (lastEval != null && lastEval.Item != null) {
                var hkCfg = (config != null && config.Hotkeys != null) ? config.Hotkeys : new HotkeyConfig();
                string kPrice = string.IsNullOrEmpty(hkCfg.SmartPriceCheck) ? "Alt+W" : hkCfg.SmartPriceCheck;
                string kSite = string.IsNullOrEmpty(hkCfg.OpenTradeInBrowser) ? "Alt+E" : hkCfg.OpenTradeInBrowser;
                DrawItemResultCard(g, screenW, barY + barH + 6, lastEval, kPrice, kSite);
            }
        }

        private static void DrawItemResultCard(Graphics g, int screenW, int topY, CellEvalResult eval, string priceCheckKey = "Alt+W", string openTradeKey = "Alt+E") {
            var item = eval.Item;
            Color accent = GetVerdictColor(eval.Verdict);
            string verdictTxt = GetVerdictLabel(eval.Verdict);

            // Collect visual stat chips (up to 4 top scored mods + pDPS/Def highlight)
            var chips = new List<Tuple<string, Color>>();
            if (item.PhysicalDpsQ20 >= 300) {
                chips.Add(Tuple.Create(string.Format("pDPS {0:0}", item.PhysicalDpsQ20), Color.FromArgb(255, 52, 211, 153)));
            } else if (item.TotalDpsQ20 >= 350) {
                chips.Add(Tuple.Create(string.Format("DPS {0:0}", item.TotalDpsQ20), Color.FromArgb(255, 52, 211, 153)));
            }
            if (item.ArmourQ20 >= 900) chips.Add(Tuple.Create("AR " + item.ArmourQ20, Color.FromArgb(255, 148, 163, 184)));
            if (item.EvasionQ20 >= 900) chips.Add(Tuple.Create("EV " + item.EvasionQ20, Color.FromArgb(255, 148, 163, 184)));
            if (item.EnergyShieldQ20 >= 300) chips.Add(Tuple.Create("ES " + item.EnergyShieldQ20, Color.FromArgb(255, 125, 211, 252)));
            if (item.Category == "WAYSTONE") {
                if (item.WaystoneTier > 0) chips.Add(Tuple.Create("T" + item.WaystoneTier, item.WaystoneTier >= 15 ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 148, 163, 184)));
                if (item.MapItemRarity > 0) chips.Add(Tuple.Create("IIR +" + item.MapItemRarity + "%", Color.FromArgb(255, 250, 204, 21)));
                if (item.MapPackSize > 0) chips.Add(Tuple.Create("Pack +" + item.MapPackSize + "%", Color.FromArgb(255, 96, 165, 250)));
                if (item.MapMonsterRarity > 0 && chips.Count < 4) chips.Add(Tuple.Create("MRar +" + item.MapMonsterRarity + "%", Color.FromArgb(255, 192, 132, 252)));
                if (item.MapRevives.HasValue && chips.Count < 5) chips.Add(Tuple.Create("Rev " + item.MapRevives.Value, item.MapRevives.Value == 0 ? Color.FromArgb(255, 240, 118, 124) : Color.FromArgb(255, 148, 163, 184)));
                if (item.MapDeliriumPct > 0 && chips.Count < 5) chips.Add(Tuple.Create("Delirium " + item.MapDeliriumPct + "%", Color.FromArgb(255, 180, 216, 240)));
            }
            if (item.Category == "TABLET" && item.TabletUsesRemaining.HasValue) {
                int u = item.TabletUsesRemaining.Value;
                Color uCol = u >= 8 ? Color.FromArgb(255, 52, 211, 153) : (u >= 5 ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 240, 118, 124));
                chips.Add(Tuple.Create(string.Format(UiText.T("{0} uses", "{0} исп."), u), uCol));
            }
            if (item.GameTier1Count > 0) chips.Add(Tuple.Create("Alt: " + item.GameTier1Count + "×T1", Color.FromArgb(255, 250, 204, 21)));
            if (item.GameTier2Count > 0 && chips.Count < 4) chips.Add(Tuple.Create("Alt: " + item.GameTier2Count + "×T2", Color.FromArgb(255, 96, 165, 250)));
            if (item.HasForgemarkedMod && chips.Count < 5) chips.Add(Tuple.Create("CoW", Color.FromArgb(255, 232, 118, 118)));
            else if (item.HasFracturedMod && chips.Count < 5) chips.Add(Tuple.Create("Fractured", Color.FromArgb(255, 214, 186, 128)));
            if (item.HasDesecratedMod && chips.Count < 5) chips.Add(Tuple.Create("Abyss", Color.FromArgb(255, 134, 198, 92)));
            if (item.HasCraftedMod && chips.Count < 5) chips.Add(Tuple.Create("Crafted", Color.FromArgb(255, 180, 216, 240)));
            if (item.EnchantLines != null && item.EnchantLines.Count > 0 && chips.Count < 5) chips.Add(Tuple.Create("Delirium", Color.FromArgb(255, 180, 216, 240)));
            if (item.RollPercentileSamples >= 1 && chips.Count < 5) {
                Color rCol = item.AvgRollPercentile >= 75
                    ? Color.FromArgb(255, 52, 211, 153)
                    : Color.FromArgb(255, 148, 163, 184);
                chips.Add(Tuple.Create(string.Format("Roll {0:0}%", item.AvgRollPercentile), rCol));
            }

            if (eval.Matrix != null && eval.Matrix.ScoredMods != null) {
                foreach (var sm in eval.Matrix.ScoredMods) {
                    if (chips.Count >= 5) break;
                    string tLbl = !string.IsNullOrEmpty(sm.Tier) ? sm.Tier : "T3";
                    string label = sm.IsBoolean
                        ? string.Format("{0} {1}", tLbl, ShortenModLabel(sm.Name))
                        : string.Format("{0} {1} ({2:0.#})", tLbl, ShortenModLabel(sm.Name), sm.RolledValue);
                    Color cCol = tLbl == "T1"
                        ? Color.FromArgb(255, 250, 204, 21)
                        : (tLbl == "T2" ? Color.FromArgb(255, 96, 165, 250) : Color.FromArgb(255, 156, 163, 175));
                    chips.Add(Tuple.Create(label, cCol));
                }
            }

            bool hasChips = chips.Count > 0;
            bool hasBuildFit = eval.BuildFit != null && eval.BuildFit.Enabled && !string.IsNullOrEmpty(eval.BuildFit.SummaryRu);
            bool hasPriceCheck = eval.LivePriceCheck != null;
            int cardW = Math.Min(screenW - 24, 670);
            int cardH = (hasChips ? 116 : 88) + (hasBuildFit ? 26 : 0) + (hasPriceCheck ? 46 : 0);
            int cardX = (screenW - cardW) / 2;

            using (var cBg = new SolidBrush(Color.FromArgb(255, 16, 20, 28)))
            using (var cBorder = new Pen(BlendOnDark(accent, 0.72), 1.5f))
            using (var accentStripe = new SolidBrush(accent))
            using (var badgeFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var nameFont = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (var metaFont = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            using (var priceFont = new Font("Segoe UI", 13.5f, FontStyle.Bold))
            using (var subPriceFont = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            using (var chipFont = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (var tipFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var singleFmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var rightFmt = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {

                // Sharp 100%-opaque outer frame -> zero magenta halo!
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(cBg, cardX, topY, cardW, cardH);
                g.DrawRectangle(cBorder, cardX, topY, cardW, cardH);

                // Left colored verdict stripe
                g.FillRectangle(accentStripe, cardX + 1, topY + 1, 4, cardH - 2);

                // Inner elements sit over opaque dark slate -> safe to AntiAlias!
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // Verdict pill (top-left)
                SizeF vSz = g.MeasureString(verdictTxt, badgeFont);
                float vW = Math.Max(78f, vSz.Width + 14f);
                var vRect = new RectangleF(cardX + 14, topY + 11, vW, 24);
                using (var vPath = CreateRoundedRect(vRect, 5f))
                using (var vBg = new SolidBrush(BlendOnDark(accent, 0.22)))
                using (var vPen = new Pen(accent, 1.2f))
                using (var vBrush = new SolidBrush(accent)) {
                    g.FillPath(vBg, vPath);
                    g.DrawPath(vPen, vPath);
                    var cFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(verdictTxt, badgeFont, vBrush, vRect, cFmt);
                }

                // Right-side big price block
                float priceBlockW = 165f;
                float priceX = cardX + cardW - priceBlockW - 12;
                string bigPrice = !string.IsNullOrEmpty(eval.PriceBig)
                    ? eval.PriceBig
                    : (!string.IsNullOrEmpty(eval.PriceHint) ? eval.PriceHint : verdictTxt);
                string subPrice = eval.PriceSub ?? "";
                using (var pBrush = new SolidBrush(eval.Verdict == EvalVerdict.Junk ? Color.FromArgb(255, 224, 110, 115) : accent))
                using (var spBrush = new SolidBrush(Color.FromArgb(255, 170, 185, 205))) {
                    g.DrawString(bigPrice, priceFont, pBrush, new RectangleF(priceX, topY + 7, priceBlockW, 24), rightFmt);
                    if (!string.IsNullOrEmpty(subPrice)) {
                        g.DrawString(subPrice, subPriceFont, spBrush, new RectangleF(priceX, topY + 32, priceBlockW, 16), rightFmt);
                    }
                }

                // Center: Item Name + Category/Meta
                float titleX = vRect.Right + 10;
                float titleW = Math.Max(120f, priceX - titleX - 8);
                string titleStr = !string.IsNullOrEmpty(item.Title) ? item.Title : (item.BaseType ?? item.Category);
                string lvlPart = item.ItemLevel.HasValue
                    ? (item.RequiresLevel.HasValue
                        ? string.Format(" • iLvl {0} (Req {1})", item.ItemLevel.Value, item.RequiresLevel.Value)
                        : (" • iLvl " + item.ItemLevel.Value))
                    : (item.RequiresLevel.HasValue ? (" • Req " + item.RequiresLevel.Value) : "");
                string psPart = (item.PrefixCount > 0 || item.SuffixCount > 0)
                    ? string.Format(" • {0}P/{1}S", item.PrefixCount, item.SuffixCount)
                    : "";
                string corrPart = item.IsCorrupted ? " • Corrupted" : "";
                string metaStr = string.Format("{0}  •  {1}×{2}  •  {3}{4}{5}{6}",
                    item.Category, eval.SpanCols, eval.SpanRows, item.Rarity, lvlPart, psPart, corrPart);

                using (var nBrush = new SolidBrush(GetRarityColor(item.Rarity)))
                using (var mBrush = new SolidBrush(Color.FromArgb(255, 155, 170, 192))) {
                    g.DrawString(titleStr, nameFont, nBrush, new RectangleF(titleX, topY + 9, titleW, 20), singleFmt);
                    g.DrawString(metaStr, metaFont, mBrush, new RectangleF(titleX, topY + 30, titleW, 16), singleFmt);
                }

                // Divider line (opaque muted slate)
                float yCur = topY + 52;
                using (var divPen = new Pen(Color.FromArgb(255, 44, 56, 74), 1f)) {
                    g.DrawLine(divPen, cardX + 14, yCur, cardX + cardW - 14, yCur);
                }
                yCur += 6;

                // Row 2: Stat Chips (opaque pre-blended fills -> zero pink artifacts!)
                if (hasChips) {
                    float cx = cardX + 14;
                    float maxX = cardX + cardW - 14;
                    foreach (var ch in chips) {
                        SizeF cSz = g.MeasureString(ch.Item1, chipFont);
                        float cw = cSz.Width + 10;
                        if (cx + cw > maxX) break;
                        var chRect = new RectangleF(cx, yCur, cw, 20);
                        using (var chPath = CreateRoundedRect(chRect, 4f))
                        using (var chBg = new SolidBrush(BlendOnDark(ch.Item2, 0.16)))
                        using (var chPen = new Pen(BlendOnDark(ch.Item2, 0.65), 1f))
                        using (var chBrush = new SolidBrush(ch.Item2)) {
                            g.FillPath(chBg, chPath);
                            g.DrawPath(chPen, chPath);
                            g.DrawString(ch.Item1, chipFont, chBrush, cx + 5, yCur + 2);
                        }
                        cx += cw + 6;
                    }
                    yCur += 26;
                }

                // Row 2b: Personal Build Fit Strip (Hru_MadaraDuelist — Eviscerate Master at Arms)
                if (hasBuildFit) {
                    var bf = eval.BuildFit;
                    Color bfCol = bf.Grade == BuildFitGrade.BiS
                        ? Color.FromArgb(255, 196, 136, 255)
                        : (bf.Grade == BuildFitGrade.Good
                            ? Color.FromArgb(255, 45, 212, 191)
                            : (bf.Grade == BuildFitGrade.Maybe ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 148, 163, 184)));
                    string bBadge = !string.IsNullOrEmpty(bf.BadgeText) ? bf.BadgeText : UiText.T("BUILD", "БИЛД");
                    SizeF bSz = g.MeasureString(bBadge, chipFont);
                    float bW = Math.Max(82f, bSz.Width + 12f);
                    var bRect = new RectangleF(cardX + 14, yCur, bW, 19);
                    using (var bPath = CreateRoundedRect(bRect, 4f))
                    using (var bBg = new SolidBrush(BlendOnDark(bfCol, 0.18)))
                    using (var bPen = new Pen(BlendOnDark(bfCol, 0.72), 1f))
                    using (var bFg = new SolidBrush(bfCol))
                    using (var bTxtBrush = new SolidBrush(bf.Grade == BuildFitGrade.OffBuild
                        ? Color.FromArgb(255, 165, 176, 194)
                        : Color.FromArgb(255, 232, 238, 248))) {
                        g.FillPath(bBg, bPath);
                        g.DrawPath(bPen, bPath);
                        var cFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString(bBadge, chipFont, bFg, bRect, cFmt);
                        float tx = bRect.Right + 8;
                        g.DrawString(bf.SummaryRu, tipFont, bTxtBrush, new RectangleF(tx, yCur + 1, cardX + cardW - 14 - tx, 19), singleFmt);
                    }
                    yCur += 25;
                }

                // Row 3: Tip / Concrete Junk Review
                if (eval.Verdict == EvalVerdict.Junk) {
                    string junkTxt = !string.IsNullOrEmpty(eval.JunkReview)
                        ? eval.JunkReview
                        : (!string.IsNullOrEmpty(eval.FriendlyTip) ? eval.FriendlyTip : (eval.Reason ?? ""));
                    using (var lblFont = new Font("Segoe UI", 8.2f, FontStyle.Bold))
                    using (var lblBrush = new SolidBrush(Color.FromArgb(255, 240, 118, 124)))
                    using (var tipBrush = new SolidBrush(Color.FromArgb(255, 232, 236, 244))) {
                        string prefix = UiText.T("Why junk: ", "Почему мусор: ");
                        float pw = g.MeasureString(prefix, lblFont).Width;
                        g.DrawString(prefix, lblFont, lblBrush, cardX + 14, yCur + 1);
                        g.DrawString(junkTxt, tipFont, tipBrush, new RectangleF(cardX + 14 + pw, yCur, cardW - 28 - pw, 22), singleFmt);
                    }
                } else {
                    string tip = !string.IsNullOrEmpty(eval.FriendlyTip) ? eval.FriendlyTip : (eval.Reason ?? "");
                    if (!hasPriceCheck && (eval.Verdict == EvalVerdict.Check || eval.Verdict == EvalVerdict.Craft)) {
                        tip = tip + "  •  [" + priceCheckKey + "] " + UiText.T("price check", "прайсчек");
                    }
                    using (var tipBrush = new SolidBrush(Color.FromArgb(255, 224, 232, 244))) {
                        g.DrawString(tip, tipFont, tipBrush, new RectangleF(cardX + 14, yCur, cardW - 28, 22), singleFmt);
                    }
                }
                yCur += 24;

                // Row 4: Smart Live Price Check Strip (Alt+W results + Valued Filters + Alt+E Open Site)
                if (hasPriceCheck) {
                    var pc = eval.LivePriceCheck;
                    using (var divPen = new Pen(Color.FromArgb(255, 44, 56, 74), 1f)) {
                        g.DrawLine(divPen, cardX + 14, yCur - 2, cardX + cardW - 14, yCur - 2);
                    }
                    yCur += 3;

                    bool hasLots = pc.Samples != null && pc.Samples.Count > 0;
                    Color pcCol = hasLots ? Color.FromArgb(255, 250, 214, 118) : Color.FromArgb(255, 240, 134, 138);
                    string pcBadgeTxt = UiText.T("PRICE", "ПРАЙСЧЕК");
                    float pcBadgeW = Math.Max(64f, g.MeasureString(pcBadgeTxt, chipFont).Width + 14f);
                    var pcBadgeRect = new RectangleF(cardX + 14, yCur, pcBadgeW, 18f);
                    using (var pcPath = CreateRoundedRect(pcBadgeRect, 4f))
                    using (var pcBg = new SolidBrush(BlendOnDark(pcCol, 0.18)))
                    using (var pcPen = new Pen(BlendOnDark(pcCol, 0.72), 1f))
                    using (var pcFg = new SolidBrush(pcCol))
                    using (var lotBrush = new SolidBrush(Color.FromArgb(255, 238, 242, 250)))
                    using (var fltBrush = new SolidBrush(Color.FromArgb(255, 148, 198, 224))) {
                        g.FillPath(pcBg, pcPath);
                        g.DrawPath(pcPen, pcPath);
                        var cFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString(pcBadgeTxt, chipFont, pcFg, pcBadgeRect, cFmt);

                        float rightMargin = cardX + cardW - 14;
                        if (!string.IsNullOrEmpty(pc.TradeUrl)) {
                            string siteLbl = openTradeKey + UiText.T("  Trade", "  Сайт");
                            float openW = Math.Max(88f, g.MeasureString(siteLbl, chipFont).Width + 14f);
                            var openRect = new RectangleF(rightMargin - openW, yCur, openW, 18f);
                            using (var oPath = CreateRoundedRect(openRect, 4f))
                            using (var oBg = new SolidBrush(Color.FromArgb(255, 24, 42, 62)))
                            using (var oPen = new Pen(Color.FromArgb(255, 64, 148, 208), 1f))
                            using (var oFg = new SolidBrush(Color.FromArgb(255, 136, 214, 255))) {
                                g.FillPath(oBg, oPath);
                                g.DrawPath(oPen, oPath);
                                g.DrawString(siteLbl, chipFont, oFg, openRect, cFmt);
                            }
                            rightMargin = openRect.Left - 8f;
                        }

                        string line1;
                        if (hasLots) {
                            var lotPrices = new List<string>();
                            for (int i = 0; i < Math.Min(5, pc.Samples.Count); i++) {
                                lotPrices.Add(string.Format("{0:0.#}{1}", pc.Samples[i].Amount, FormatShortCurrency(pc.Samples[i].Currency)));
                            }
                            string baseNote = !string.IsNullOrEmpty(pc.BaseFloorText) ? (UiText.T("  | base floor: ", "  | дно базы: ") + pc.BaseFloorText) : "";
                            line1 = string.Format(UiText.T("Lots ({0}): {1}{2}", "Лоты ({0}): {1}{2}"), pc.TotalListings, string.Join(" · ", lotPrices.ToArray()), baseNote);
                        } else if (pc.CooldownSec > 0) {
                            line1 = string.Format(UiText.T("Trade API rate limit - retry {0} in {1}s", "Trade API лимит — повтори {0} через {1}с"), priceCheckKey, pc.CooldownSec);
                        } else if (!string.IsNullOrEmpty(pc.Error)) {
                            line1 = pc.Error;
                        } else {
                            line1 = UiText.T("No comparable listings found even after relaxing filters", "Аналогичных лотов не найдено даже при смягчённых фильтрах");
                        }

                        float tx = pcBadgeRect.Right + 8;
                        g.DrawString(line1, tipFont, lotBrush, new RectangleF(tx, yCur + 1, Math.Max(60f, rightMargin - tx), 18), singleFmt);

                        // Line 2: Which valued stats were used & how many useless stats were ignored!
                        string filterList = (pc.AppliedFilters != null && pc.AppliedFilters.Count > 0)
                            ? string.Join(", ", pc.AppliedFilters.ToArray())
                            : "-";
                        string ignPart = pc.IgnoredModCount > 0 ? string.Format(UiText.T(", -{0} filler", ", -{0} мус."), pc.IgnoredModCount) : "";
                        string tolLbl = pc.IsBaseCraftSearch
                            ? UiText.T("base", "база")
                            : (pc.ToleranceUsed > 0 ? string.Format("~{0:0}%{1}", pc.ToleranceUsed * 100.0, ignPart) : UiText.T("unique", "уник"));
                        string line2 = string.Format(UiText.T("Filter ({0}): {1}", "Фильтр ({0}): {1}"), tolLbl, filterList);
                        g.DrawString(line2, metaFont, fltBrush, new RectangleF(cardX + 14, yCur + 21, cardW - 28, 16), singleFmt);
                    }
                }
            }
        }
    }
}
