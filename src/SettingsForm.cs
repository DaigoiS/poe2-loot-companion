using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Poe2LootCompanion {
    public class SettingsForm : Form {
        private readonly AppConfig _config;
        private readonly string _appBaseDir;
        private readonly Action _requestExitForUpdate;
        private ComboBox _cmbLang;
        private CheckBox _chkGfnMode;
        private NumericUpDown _numMinPrice;
        private ComboBox _cmbMinCurrency;
        private readonly Dictionary<string, TextBox> _hkBoxes = new Dictionary<string, TextBox>();
        private Label _lblError;
        private Button _btnUpdate;
        private bool _isUpdating;

        private static readonly Color BgDark = Color.FromArgb(20, 24, 34);
        private static readonly Color PanelDark = Color.FromArgb(28, 34, 48);
        private static readonly Color InputDark = Color.FromArgb(14, 18, 26);
        private static readonly Color GoldAccent = Color.FromArgb(234, 194, 96);
        private static readonly Color TextLight = Color.FromArgb(232, 238, 248);
        private static readonly Color TextMuted = Color.FromArgb(160, 174, 196);

        public SettingsForm(AppConfig config, string appBaseDir = null, Action requestExitForUpdate = null) {
            _config = config;
            _appBaseDir = appBaseDir;
            _requestExitForUpdate = requestExitForUpdate;
            BuildUi();
            LoadValuesFromConfig();
        }

        private void BuildUi() {
            this.Text = UiText.T("PoE2 Loot Companion - Settings", "PoE2 Loot Companion — Настройки");
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.TopMost = true;
            this.BackColor = BgDark;
            this.ForeColor = TextLight;
            this.Font = new Font("Segoe UI", 9.2f, FontStyle.Regular);
            this.ClientSize = new Size(490, 560);

            try {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) this.Icon = appIcon;
            } catch { }

            int y = 14;

            var lblTitle = new Label {
                Text = UiText.T("Overlay Settings  v", "Настройки оверлея  v") + AppVersion.Current,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = GoldAccent,
                Location = new Point(18, y),
                AutoSize = true
            };
            this.Controls.Add(lblTitle);

            _btnUpdate = CreateDarkButton(UiText.T("↻ Update", "↻ Обновить"), new Point(358, y - 2), 116, Color.FromArgb(30, 74, 120), Color.FromArgb(214, 238, 255));
            _btnUpdate.Height = 28;
            _btnUpdate.Font = new Font("Segoe UI", 8.6f, FontStyle.Bold);
            _btnUpdate.Click += OnUpdateClick;
            this.Controls.Add(_btnUpdate);
            y += 34;

            // Section 1: General (Language, Mode, Min Price)
            var grpGen = new Panel {
                BackColor = PanelDark,
                Location = new Point(16, y),
                Size = new Size(458, 126)
            };
            this.Controls.Add(grpGen);

            grpGen.Controls.Add(new Label {
                Text = UiText.T("PoE 2 Client / UI Language:", "Язык клиента PoE 2:"),
                ForeColor = TextLight,
                Location = new Point(14, 15),
                Size = new Size(195, 22)
            });
            _cmbLang = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = InputDark,
                ForeColor = TextLight,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(214, 12),
                Size = new Size(228, 26)
            };
            _cmbLang.Items.Add("Русский (RU) - ru.pathofexile.com");
            _cmbLang.Items.Add("English (EN) - pathofexile.com");
            _cmbLang.Items.Add(UiText.T("Auto (EN + RU)", "Авто (RU + EN)"));
            grpGen.Controls.Add(_cmbLang);

            grpGen.Controls.Add(new Label {
                Text = UiText.T("Min Price (< is Junk):", "Мин. цена (ниже — мусор):"),
                ForeColor = TextLight,
                Location = new Point(14, 52),
                Size = new Size(195, 22)
            });
            _numMinPrice = new NumericUpDown {
                DecimalPlaces = 1,
                Increment = 1.0M,
                Minimum = 0.1M,
                Maximum = 10000.0M,
                BackColor = InputDark,
                ForeColor = GoldAccent,
                Location = new Point(214, 49),
                Size = new Size(84, 24)
            };
            grpGen.Controls.Add(_numMinPrice);

            _cmbMinCurrency = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = InputDark,
                ForeColor = TextLight,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(304, 48),
                Size = new Size(138, 26)
            };
            _cmbMinCurrency.Items.Add("Exalted Orb");
            _cmbMinCurrency.Items.Add("Chaos Orb");
            _cmbMinCurrency.Items.Add("Divine Orb");
            _cmbMinCurrency.SelectedIndexChanged += (s, ev) => {
                // Use finer step (0.1) for Divine Orb, 0.5 for Chaos, 1 for Exalted
                if (_cmbMinCurrency.SelectedIndex == 2) _numMinPrice.Increment = 0.1M;
                else if (_cmbMinCurrency.SelectedIndex == 1) _numMinPrice.Increment = 0.5M;
                else _numMinPrice.Increment = 1.0M;
            };
            grpGen.Controls.Add(_cmbMinCurrency);

            _chkGfnMode = new CheckBox {
                Text = UiText.T("GeForce NOW cloud mode (enable F2 OCR / fallback)", "Режим облака GeForce NOW (включить OCR по F2 / фоллбэк)"),
                ForeColor = TextLight,
                Location = new Point(14, 88),
                Size = new Size(432, 24),
                FlatStyle = FlatStyle.Standard
            };
            grpGen.Controls.Add(_chkGfnMode);

            y += 138;

            // Section 2: Hotkeys
            var lblHkHead = new Label {
                Text = UiText.T("Hotkeys (click a box and press a new key combination):", "Горячие клавиши (кликни в поле и нажми новую комбинацию):"),
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                ForeColor = GoldAccent,
                Location = new Point(18, y),
                AutoSize = true
            };
            this.Controls.Add(lblHkHead);
            y += 24;

            var grpHk = new Panel {
                BackColor = PanelDark,
                Location = new Point(16, y),
                Size = new Size(458, 294)
            };
            this.Controls.Add(grpHk);

            var hkDefs = new Tuple<string, string>[] {
                Tuple.Create("checkClip",  UiText.T("Evaluate item (Local PoE 2 / Clipboard)", "Оценить предмет (Локальный PoE 2 / буфер)")),
                Tuple.Create("checkOcr",   UiText.T("Evaluate item (GFN / Screen OCR)", "Оценить предмет (GFN / экранный OCR)")),
                Tuple.Create("priceCheck", UiText.T("Smart price check (valuable stats on Trade)", "Умный прайсчек (ценные статы на Trade)")),
                Tuple.Create("openTrade",  UiText.T("Open price check on Trade site", "Открыть результат прайсчека на сайте")),
                Tuple.Create("toggle",     UiText.T("Show / hide overlay", "Показать / скрыть оверлей")),
                Tuple.Create("clear",      UiText.T("Clear all grid highlights", "Сбросить все рамки на сетке")),
                Tuple.Create("stashGrid",  UiText.T("Toggle stash grid (24x24 / 12x12)", "Переключить сетку сундука (24×24 / 12×12)")),
                Tuple.Create("settings",   UiText.T("Open settings window", "Открыть окно настроек")),
                Tuple.Create("exit",       UiText.T("Exit overlay", "Закрыть оверлей"))
            };

            int hy = 12;
            foreach (var def in hkDefs) {
                grpHk.Controls.Add(new Label {
                    Text = def.Item2,
                    ForeColor = TextLight,
                    Location = new Point(14, hy + 3),
                    Size = new Size(304, 22)
                });
                var tb = new TextBox {
                    ReadOnly = true,
                    BackColor = InputDark,
                    ForeColor = GoldAccent,
                    BorderStyle = BorderStyle.FixedSingle,
                    TextAlign = HorizontalAlignment.Center,
                    Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                    Location = new Point(324, hy),
                    Size = new Size(118, 24),
                    Cursor = Cursors.Hand
                };
                tb.Enter += (s, e) => {
                    tb.BackColor = Color.FromArgb(26, 46, 68);
                };
                tb.Leave += (s, e) => {
                    tb.BackColor = InputDark;
                };
                tb.KeyDown += OnHotkeyBoxKeyDown;
                grpHk.Controls.Add(tb);
                _hkBoxes[def.Item1] = tb;
                hy += 31;
            }

            y += 302;

            _lblError = new Label {
                Text = UiText.T("Tip: native Ctrl+C on an item also works in local PoE 2.", "Подсказка: в локальном PoE 2 работает и обычный Ctrl+C по предмету."),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.3f),
                Location = new Point(18, y),
                Size = new Size(456, 20)
            };
            this.Controls.Add(_lblError);
            y += 26;

            // Buttons row
            var btnReset = CreateDarkButton(UiText.T("Defaults", "По умолчанию"), new Point(16, y), 124, Color.FromArgb(42, 50, 68), TextLight);
            btnReset.Click += (s, e) => ResetDefaults();
            this.Controls.Add(btnReset);

            var btnCancel = CreateDarkButton(UiText.T("Cancel", "Отмена"), new Point(256, y), 100, Color.FromArgb(46, 52, 66), TextLight);
            btnCancel.Click += (s, e) => {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };
            this.Controls.Add(btnCancel);

            var btnSave = CreateDarkButton(UiText.T("Save", "Сохранить"), new Point(364, y), 110, Color.FromArgb(20, 150, 96), Color.White);
            btnSave.Font = new Font("Segoe UI", 9.2f, FontStyle.Bold);
            btnSave.Click += OnSaveClick;
            this.Controls.Add(btnSave);
        }

        private static Button CreateDarkButton(string text, Point loc, int width, Color bg, Color fg) {
            var b = new Button {
                Text = text,
                Location = loc,
                Size = new Size(width, 32),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(90, 102, 126);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private void LoadValuesFromConfig() {
            string lang = (_config.GameLanguage ?? "en").ToLowerInvariant();
            if (lang == "ru") _cmbLang.SelectedIndex = 0;
            else if (lang == "auto") _cmbLang.SelectedIndex = 2;
            else _cmbLang.SelectedIndex = 1;

            decimal minVal = 1.0M;
            string minCurr = "chaos";
            if (_config.Pricing != null) {
                double rawVal = _config.Pricing.MinPriceValue > 0 ? _config.Pricing.MinPriceValue : _config.Pricing.MinPriceChaos;
                minVal = Math.Max(0.1M, Math.Min(10000.0M, (decimal)rawVal));
                minCurr = PricingConfig.NormalizeCurrency(_config.Pricing.MinPriceCurrency);
            }
            _numMinPrice.Value = minVal;
            _cmbMinCurrency.SelectedIndex = minCurr == "exalted" ? 0 : (minCurr == "divine" ? 2 : 1);
            _chkGfnMode.Checked = _config.Overlay == null || _config.Overlay.GfnOcrFallback;

            var hk = _config.Hotkeys ?? new HotkeyConfig();
            _hkBoxes["checkClip"].Text = string.IsNullOrEmpty(hk.CheckItemClipboard) ? "Alt+D" : hk.CheckItemClipboard;
            _hkBoxes["checkOcr"].Text = string.IsNullOrEmpty(hk.CheckItemOcr) ? "F2" : hk.CheckItemOcr;
            _hkBoxes["priceCheck"].Text = string.IsNullOrEmpty(hk.SmartPriceCheck) ? "Alt+W" : hk.SmartPriceCheck;
            _hkBoxes["openTrade"].Text = string.IsNullOrEmpty(hk.OpenTradeInBrowser) ? "Alt+E" : hk.OpenTradeInBrowser;
            _hkBoxes["toggle"].Text = string.IsNullOrEmpty(hk.ToggleScanAndRefresh) ? "Alt+Q" : hk.ToggleScanAndRefresh;
            _hkBoxes["clear"].Text = string.IsNullOrEmpty(hk.ClearHighlights) ? "Alt+C" : hk.ClearHighlights;
            _hkBoxes["stashGrid"].Text = string.IsNullOrEmpty(hk.ToggleStashGrid) ? "Alt+T" : hk.ToggleStashGrid;
            _hkBoxes["settings"].Text = string.IsNullOrEmpty(hk.OpenSettings) ? "Alt+S" : hk.OpenSettings;
            _hkBoxes["exit"].Text = string.IsNullOrEmpty(hk.Exit) ? "Alt+X" : hk.Exit;
        }

        private void ResetDefaults() {
            var def = new HotkeyConfig();
            _hkBoxes["checkClip"].Text = def.CheckItemClipboard;
            _hkBoxes["checkOcr"].Text = def.CheckItemOcr;
            _hkBoxes["priceCheck"].Text = def.SmartPriceCheck;
            _hkBoxes["openTrade"].Text = def.OpenTradeInBrowser;
            _hkBoxes["toggle"].Text = def.ToggleScanAndRefresh;
            _hkBoxes["clear"].Text = def.ClearHighlights;
            _hkBoxes["stashGrid"].Text = def.ToggleStashGrid;
            _hkBoxes["settings"].Text = def.OpenSettings;
            _hkBoxes["exit"].Text = def.Exit;
            _numMinPrice.Value = 1.0M;
            _cmbMinCurrency.SelectedIndex = 1; // Chaos Orb
            _lblError.ForeColor = TextMuted;
            _lblError.Text = UiText.T("Hotkeys reset to defaults.", "Горячие клавиши сброшены на значения по умолчанию.");
        }

        private void OnHotkeyBoxKeyDown(object sender, KeyEventArgs e) {
            e.SuppressKeyPress = true;
            e.Handled = true;
            var tb = sender as TextBox;
            if (tb == null) return;

            if (e.KeyCode == Keys.Escape) {
                this.ActiveControl = null;
                return;
            }
            // Ignore bare modifier presses
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey ||
                e.KeyCode == Keys.LControlKey || e.KeyCode == Keys.RControlKey ||
                e.KeyCode == Keys.LMenu || e.KeyCode == Keys.RMenu ||
                e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey) {
                return;
            }

            int vk = (int)e.KeyCode;
            string formatted = HotkeyBinding.FormatDisplay(vk, e.Alt, e.Control, e.Shift);
            if (string.IsNullOrEmpty(formatted)) {
                _lblError.ForeColor = Color.FromArgb(250, 128, 128);
                _lblError.Text = UiText.T("Unsupported key. Use F1-F12, A-Z, 0-9 with Alt/Ctrl/Shift.", "Эта клавиша не поддерживается — используй F1–F12, A–Z, 0–9 + Alt/Ctrl/Shift.");
                return;
            }
            // Prevent binding bare letters (would conflict with typing in PoE2 chat!)
            bool isFuncKey = (vk >= 0x70 && vk <= 0x7B);
            if (!isFuncKey && !e.Alt && !e.Control) {
                _lblError.ForeColor = Color.FromArgb(250, 184, 80);
                _lblError.Text = UiText.T("Letters/digits require Alt or Ctrl to avoid interfering with chat.", "Для букв/цифр добавь Alt или Ctrl (иначе перехватит чат в игре)!");
                return;
            }

            tb.Text = formatted;
            _lblError.ForeColor = Color.FromArgb(110, 224, 165);
            _lblError.Text = UiText.T("Bound: ", "Назначено: ") + formatted;
        }

        private void OnUpdateClick(object sender, EventArgs e) {
            if (_isUpdating) return;
            string repo = AutoUpdater.ResolveRepo(_config);
            if (string.IsNullOrEmpty(repo)) {
                _lblError.ForeColor = Color.FromArgb(250, 184, 80);
                _lblError.Text = UiText.T("updateRepo is not set in config.json.", "Не задан репозиторий updateRepo в config.json.");
                return;
            }
            _isUpdating = true;
            _btnUpdate.Enabled = false;
            _btnUpdate.Text = UiText.T("Checking...", "Проверка...");
            _lblError.ForeColor = Color.FromArgb(140, 200, 255);
            _lblError.Text = UiText.T("Checking latest release on GitHub (", "Проверяю последний релиз на GitHub (") + repo + ")...";

            Task.Run(() => {
                var check = AutoUpdater.CheckLatestRelease(repo);
                try {
                    this.BeginInvoke((Action)(() => HandleUpdateCheckResult(check)));
                } catch { }
            });
        }

        private void HandleUpdateCheckResult(ReleaseCheckResult check) {
            if (!check.Success) {
                _isUpdating = false;
                _btnUpdate.Enabled = true;
                _btnUpdate.Text = UiText.T("↻ Update", "↻ Обновить");
                _lblError.ForeColor = Color.FromArgb(250, 118, 124);
                _lblError.Text = check.Error ?? UiText.T("Failed to check for updates.", "Не удалось проверить обновления.");
                return;
            }

            if (!check.UpdateAvailable) {
                _isUpdating = false;
                _btnUpdate.Enabled = true;
                _btnUpdate.Text = UiText.T("↻ Update", "↻ Обновить");
                _lblError.ForeColor = Color.FromArgb(110, 224, 165);
                _lblError.Text = UiText.T("Already up to date (v" + check.CurrentVersion + ").", "Уже установлена актуальная версия (v" + check.CurrentVersion + ").");
                return;
            }

            string msg = UiText.T(
                string.Format("Update available: {0} (current v{1}).\n\nDownload and install now?\nYour config.json will be kept and the overlay will restart automatically.", check.TagName, check.CurrentVersion),
                string.Format("Доступно обновление: {0} (текущая v{1}).\n\nСкачать и установить сейчас?\nТвои настройки (config.json) сохранятся, оверлей сам перезапустится.", check.TagName, check.CurrentVersion));
            var dr = MessageBox.Show(this, msg, UiText.T("PoE2 Loot Companion Update", "Обновление PoE2 Loot Companion"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (dr != DialogResult.Yes) {
                _isUpdating = false;
                _btnUpdate.Enabled = true;
                _btnUpdate.Text = UiText.T("↻ Update", "↻ Обновить");
                _lblError.ForeColor = TextMuted;
                _lblError.Text = UiText.T("Update " + check.TagName + " postponed.", "Обновление " + check.TagName + " отложено.");
                return;
            }

            _btnUpdate.Text = UiText.T("Downloading...", "Качаю...");
            Task.Run(() => {
                try {
                    string baseDir = !string.IsNullOrEmpty(_appBaseDir)
                        ? _appBaseDir
                        : System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
                    AutoUpdater.DownloadAndLaunchInstaller(check, baseDir, status => {
                        try {
                            this.BeginInvoke((Action)(() => {
                                _lblError.ForeColor = Color.FromArgb(140, 200, 255);
                                _lblError.Text = status;
                            }));
                        } catch { }
                    });
                    this.BeginInvoke((Action)(() => {
                        this.DialogResult = DialogResult.Cancel;
                        this.Close();
                        if (_requestExitForUpdate != null) _requestExitForUpdate();
                    }));
                } catch (Exception ex) {
                    Logger.Error("Auto-update install failed: " + ex);
                    try {
                        this.BeginInvoke((Action)(() => {
                            _isUpdating = false;
                            _btnUpdate.Enabled = true;
                            _btnUpdate.Text = UiText.T("↻ Update", "↻ Обновить");
                            _lblError.ForeColor = Color.FromArgb(250, 118, 124);
                            _lblError.Text = UiText.T("Install error: ", "Ошибка установки: ") + ex.Message;
                        }));
                    } catch { }
                }
            });
        }

        private void OnSaveClick(object sender, EventArgs e) {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _hkBoxes) {
                var parsed = HotkeyBinding.TryParse(kv.Value.Text);
                if (parsed == null || !parsed.IsValid) {
                    _lblError.ForeColor = Color.FromArgb(250, 118, 124);
                    _lblError.Text = UiText.T("Invalid hotkey: ", "Некорректная комбинация клавиш: ") + kv.Value.Text;
                    return;
                }
                if (!seen.Add(parsed.Display)) {
                    _lblError.ForeColor = Color.FromArgb(250, 118, 124);
                    _lblError.Text = UiText.T("Duplicate hotkey: " + parsed.Display + ". Assign unique keys.", "Дублирующаяся комбинация клавиш: " + parsed.Display + " — задай разные!");
                    return;
                }
            }

            _config.GameLanguage = _cmbLang.SelectedIndex == 0 ? "ru" : (_cmbLang.SelectedIndex == 2 ? "auto" : "en");
            if (_config.Pricing == null) _config.Pricing = new PricingConfig();
            string selCurr = _cmbMinCurrency.SelectedIndex == 0 ? "exalted" : (_cmbMinCurrency.SelectedIndex == 2 ? "divine" : "chaos");
            _config.Pricing.MinPriceValue = (double)_numMinPrice.Value;
            _config.Pricing.MinPriceCurrency = selCurr;
            if (selCurr == "chaos") _config.Pricing.MinPriceChaos = (double)_numMinPrice.Value;
            if (_config.Overlay == null) _config.Overlay = new OverlayConfig();
            _config.Overlay.GfnOcrFallback = _chkGfnMode.Checked;

            if (_config.Hotkeys == null) _config.Hotkeys = new HotkeyConfig();
            _config.Hotkeys.CheckItemClipboard = _hkBoxes["checkClip"].Text.Trim();
            _config.Hotkeys.CheckItemOcr = _hkBoxes["checkOcr"].Text.Trim();
            _config.Hotkeys.SmartPriceCheck = _hkBoxes["priceCheck"].Text.Trim();
            _config.Hotkeys.OpenTradeInBrowser = _hkBoxes["openTrade"].Text.Trim();
            _config.Hotkeys.ToggleScanAndRefresh = _hkBoxes["toggle"].Text.Trim();
            _config.Hotkeys.ClearHighlights = _hkBoxes["clear"].Text.Trim();
            _config.Hotkeys.ToggleStashGrid = _hkBoxes["stashGrid"].Text.Trim();
            _config.Hotkeys.OpenSettings = _hkBoxes["settings"].Text.Trim();
            _config.Hotkeys.Exit = _hkBoxes["exit"].Text.Trim();

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }
}
