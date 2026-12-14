using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using NothingHeadphoneA.Bluetooth;
using NothingHeadphoneA.Protocol;
using NothingHeadphoneA.Settings;

namespace NothingHeadphoneA.UI
{
    public class MainForm : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID_ANC = 9001;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly RfcommNothingClient _bt;
        private readonly AppSettings _settings;
        private readonly NotifyIcon _trayIcon;
        private readonly TaskbarBatteryWidget _widget;
        private readonly ContextMenuStrip _trayMenu;

        // Device state
        private bool _connected;
        private int _battery = -1;
        private bool _charging;
        private AncMode _ancMode = AncMode.Unknown;
        private AncMode _lastAncStrength = AncMode.High;
        private SimpleEqPreset _simplePreset = SimpleEqPreset.Balanced;
        private bool _advanceEqEnabled;
        private EqBand[] _bands8;
        private float _sBass, _sMid, _sTreble;
        private bool _bassBoostEnabled;
        private int _bassBoostLevel = 3;
        private SpatialAudioMode _spatialMode = SpatialAudioMode.Off;
        private bool _ldacEnabled;
        private string _firmware = "";
        private string _statusMessage = "Не подключено";
        private bool _updatingUi;
        private bool _isReconnectingAfterLdac;

        // Navigation: 0 = Home, 1 = Equalizer, 2 = Settings
        private int _activePage = 0;

        // Titlebar drag
        private bool _titleDrag;
        private Point _titleDragStart;

        // Header
        private Panel _pnlHeader;
        private PillButton _btnGear;
        private PillButton _btnClose;

        // Bottom nav
        private PillButton _navHome;
        private PillButton _navEq;

        // Pages
        private Panel _pageHome;
        private Panel _pageEq;
        private Panel _pageSettings;

        // Home page controls
        private Panel _heroBatteryCanvas;
        private PillButton _btnHeroConnect;
        private RoundedCardPanel _cardAnc;
        private NothingModeTile _tileAnc;
        private NothingModeTile _tileTrans;
        private NothingModeTile _tileOff;
        private Panel _pnlAncLevels;
        private PillButton _btnAncLow, _btnAncMid, _btnAncHigh, _btnAncAdapt;
        private RoundedCardPanel _cardEqQuick;
        private Label _lblEqSummary;
        private PillButton[] _quickEqBtns;
        private RoundedCardPanel _cardSpatial;
        private PillButton _btnSpatialConcert;
        private PillButton _btnSpatialCinema;
        private PillButton _btnSpatialOff;
        private RoundedCardPanel _cardLdac;
        private NothingToggle _tglLdac;
        private Label _lblLdacSub;

        // Equalizer page controls
        private PillButton _btnTabSimple, _btnTabAdvance;
        private Panel _pnlSimpleEq, _pnlAdvanceEq;
        private PillButton[] _presetBtns;
        private NothingSlider _sldBass, _sldMid, _sldTreble;
        private Label _lblBassVal, _lblMidVal, _lblTrebleVal;
        private NothingToggle _tglBassBoost;
        private PillButton[] _bassLevelBtns;
        private EqGraphControl _eqGraph;
        private PillButton[] _bandBtns;
        private NothingSlider _sldBandGain, _sldBandFreq, _sldBandQ;
        private Label _lblBandGain, _lblBandFreq, _lblBandQ;

        // Settings page controls
        private ComboBox _cmbDevices;
        private PillButton _btnRefresh;
        private PillButton _btnSettingsConnect;
        private NothingToggle _tglTaskbarWidget;
        private NothingToggle _tglAutoStart;
        private TextBox _txtLog;

        // Timers & lifecycle
        private System.Windows.Forms.Timer _pollTimer;
        private System.Windows.Forms.Timer _btWatchTimer;
        private System.Windows.Forms.Timer _debounceEqTimer;
        private Action _pendingDebounceAction;
        private List<BtDeviceInfo> _devices = new List<BtDeviceInfo>();
        private bool _reallyExit;
        private bool _initialized;
        private bool _watchMode;
        private bool _lastOsConnected;
        private bool _connectInProgress;
        private bool _userDisconnected;
        private DateTime _lastAutoAttempt = DateTime.MinValue;

        public MainForm(AppSettings settings, bool watchMode)
        {
            _settings = settings;
            _watchMode = watchMode;
            _bands8 = new EqBand[8];
            for (int i = 0; i < 8; i++) _bands8[i] = _settings.Saved8Bands[i].Clone();
            _sBass = _settings.SimpleBass;
            _sMid = _settings.SimpleMid;
            _sTreble = _settings.SimpleTreble;
            if (Enum.IsDefined(typeof(AncMode), _settings.LastAncLevel))
                _lastAncStrength = (AncMode)_settings.LastAncLevel;

            _bt = new RfcommNothingClient();
            _bt.PacketReceived += OnPacketReceived;
            _bt.LogMessage += OnLogMessage;
            _bt.ConnectionChanged += OnConnectionChanged;

            FormBorderStyle = FormBorderStyle.None;
            BackColor = NothingTheme.BgWindow;
            ForeColor = NothingTheme.TextPrimary;
            ClientSize = new Size(392, 692);
            StartPosition = FormStartPosition.Manual;
            Text = "Nothing Headphone (a)";
            KeyPreview = true;
            DoubleBuffered = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Hide();
            };

            _trayMenu = BuildContextMenu();
            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "Nothing Headphone (a)";
            _trayIcon.Icon = NothingTheme.CreateBatteryIcon(-1, false, false);
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) TogglePopupWindow();
            };

            _widget = new TaskbarBatteryWidget(_trayMenu);
            _widget.Clicked += TogglePopupWindow;
            _widget.PositionChangedByUser += delegate(Point p)
            {
                _settings.WidgetX = p.X;
                _settings.WidgetY = p.Y;
                _settings.Save();
            };

            BuildUi();
            ApplyRoundedWindowRegion();
            PositionPopupNearTaskbar();

            if (_settings.WidgetX >= 0 && _settings.WidgetY >= 0)
            {
                _widget.Location = new Point(_settings.WidgetX, _settings.WidgetY);
                _widget.ClampToScreen();
            }
            else
            {
                _widget.SnapToDefaultTaskbarPosition();
            }

            if (_settings.ShowTaskbarWidget && !_watchMode)
                _widget.Show();

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 30000;
            _pollTimer.Tick += delegate
            {
                if (_bt.IsConnected) _bt.SendCommand(NothingProtocol.CMD_GET_BATTERY, null);
            };
            _pollTimer.Start();

            _btWatchTimer = new System.Windows.Forms.Timer();
            _btWatchTimer.Interval = 3000;
            _btWatchTimer.Tick += OnBluetoothWatchTick;
            _btWatchTimer.Start();

            _debounceEqTimer = new System.Windows.Forms.Timer();
            _debounceEqTimer.Interval = 220;
            _debounceEqTimer.Tick += delegate
            {
                _debounceEqTimer.Stop();
                Action act = _pendingDebounceAction;
                _pendingDebounceAction = null;
                if (act != null) act();
            };

            Load += delegate { EnsureInitialized(); };
        }

        private void ApplyRoundedWindowRegion()
        {
            using (GraphicsPath p = NothingTheme.RoundedRect(new Rectangle(0, 0, Width, Height), 22))
                Region = new Region(p);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = NothingTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 22))
            using (Pen pen = new Pen(Color.FromArgb(46, 46, 54), 1.2f))
                e.Graphics.DrawPath(pen, p);
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            try { RegisterHotKey(Handle, HOTKEY_ID_ANC, MOD_CONTROL | MOD_ALT, (uint)Keys.N); } catch { }
            RefreshDeviceList();
            BtDeviceInfo target = GetPreferredNothingDevice();
            if (target != null && RfcommNothingClient.IsDeviceOsConnected(target.Address))
            {
                _lastOsConnected = true;
                ConnectToDeviceAsync(target, false);
            }
            else if (!_watchMode)
            {
                TryAutoConnect();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)Program.WM_SHOW_APP)
            {
                ShowPopupWindow();
                return;
            }
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID_ANC)
            {
                CycleAncHotkey();
                return;
            }
            base.WndProc(ref m);
        }

        private void CycleAncHotkey()
        {
            bool isAnc = (_ancMode == AncMode.High || _ancMode == AncMode.Mid ||
                          _ancMode == AncMode.Low || _ancMode == AncMode.Adaptive);
            if (isAnc) SetAncFromUi(AncMode.Transparency);
            else if (_ancMode == AncMode.Transparency) SetAncFromUi(AncMode.Off);
            else SetAncFromUi(_lastAncStrength);
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.BackColor = NothingTheme.BgCard;
            m.ForeColor = NothingTheme.TextPrimary;
            m.ShowImageMargin = false;

            m.Items.Add("Открыть Nothing Headphone (a)", null, delegate { ShowPopupWindow(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Шумоподавление", null, delegate { SetAncFromUi(_lastAncStrength); });
            m.Items.Add("Прозрачность", null, delegate { SetAncFromUi(AncMode.Transparency); });
            m.Items.Add("Выкл", null, delegate { SetAncFromUi(AncMode.Off); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Пространственный звук: Концерт", null, delegate { SetSpatialFromUi(SpatialAudioMode.Concert); });
            m.Items.Add("Пространственный звук: Театр", null, delegate { SetSpatialFromUi(SpatialAudioMode.Cinema); });
            m.Items.Add("Пространственный звук: Выкл", null, delegate { SetSpatialFromUi(SpatialAudioMode.Off); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Переподключить", null, delegate { TryAutoConnect(); });
            m.Items.Add("Сбросить позицию плашки", null, delegate
            {
                _widget.SnapToDefaultTaskbarPosition();
                _settings.WidgetX = -1;
                _settings.WidgetY = -1;
                _settings.Save();
            });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Выход", null, delegate { _reallyExit = true; Close(); });
            return m;
        }

        // ---- Minimalist Nothing OS UI ----

        private void BuildUi()
        {
            int pad = 16;
            int cw = ClientSize.Width - pad * 2; // 360px

            // Top Header (Dot-matrix Nothing title + Gear + Close)
            _pnlHeader = new Panel();
            _pnlHeader.Bounds = new Rectangle(0, 0, ClientSize.Width, 54);
            _pnlHeader.BackColor = NothingTheme.BgWindow;
            _pnlHeader.Paint += OnPaintHeader;
            _pnlHeader.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { _titleDrag = true; _titleDragStart = e.Location; }
            };
            _pnlHeader.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_titleDrag) Location = new Point(Left + e.X - _titleDragStart.X, Top + e.Y - _titleDragStart.Y);
            };
            _pnlHeader.MouseUp += delegate { _titleDrag = false; };
            Controls.Add(_pnlHeader);

            _btnGear = new PillButton();
            _btnGear.Text = "⚙";
            _btnGear.Font = new Font("Segoe UI Symbol", 11f);
            _btnGear.CornerRadius = 14;
            _btnGear.Bounds = new Rectangle(ClientSize.Width - 78, 13, 28, 28);
            _btnGear.Click += delegate { SetActivePage(_activePage == 2 ? 0 : 2); };
            _pnlHeader.Controls.Add(_btnGear);

            _btnClose = new PillButton();
            _btnClose.Text = "✕";
            _btnClose.Font = new Font("Segoe UI", 9f);
            _btnClose.CornerRadius = 14;
            _btnClose.Bounds = new Rectangle(ClientSize.Width - 44, 13, 28, 28);
            _btnClose.Click += delegate { Hide(); };
            _pnlHeader.Controls.Add(_btnClose);

            // Page host area
            Rectangle pageBounds = new Rectangle(pad, 56, cw, 572);

            _pageHome = new Panel();
            _pageHome.Bounds = pageBounds;
            _pageHome.BackColor = NothingTheme.BgWindow;
            Controls.Add(_pageHome);
            BuildHomePage(_pageHome, cw);

            _pageEq = new Panel();
            _pageEq.Bounds = pageBounds;
            _pageEq.BackColor = NothingTheme.BgWindow;
            _pageEq.Visible = false;
            Controls.Add(_pageEq);
            BuildEqPage(_pageEq, cw);

            _pageSettings = new Panel();
            _pageSettings.Bounds = pageBounds;
            _pageSettings.BackColor = NothingTheme.BgWindow;
            _pageSettings.Visible = false;
            Controls.Add(_pageSettings);
            BuildSettingsPage(_pageSettings, cw);

            // Clean Bottom Navigation Pill Bar
            int navY = ClientSize.Height - 52;
            int navW = (cw - 10) / 2;
            _navHome = new PillButton();
            _navHome.Text = "Главная";
            _navHome.CornerRadius = 18;
            _navHome.Bounds = new Rectangle(pad, navY, navW, 36);
            _navHome.Click += delegate { SetActivePage(0); };
            Controls.Add(_navHome);

            _navEq = new PillButton();
            _navEq.Text = "Эквалайзер";
            _navEq.CornerRadius = 18;
            _navEq.Bounds = new Rectangle(pad + navW + 10, navY, navW, 36);
            _navEq.Click += delegate { SetActivePage(1); };
            Controls.Add(_navEq);

            UpdateUiState();
        }

        private void OnPaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Signature Nothing Red/Muted status dot
            Color dot = _connected ? NothingTheme.AccentRed : Color.FromArgb(65, 65, 74);
            using (SolidBrush db = new SolidBrush(dot))
                g.FillEllipse(db, 18, 23, 8, 8);

            // Authentic 5x7 dot-matrix Nothing title!
            DotMatrixFont.Draw(g, "HEADPHONE (a)", 34, 18, 2.2f, 2.75f, NothingTheme.TextPrimary);
        }

        private void BuildHomePage(Panel page, int cw)
        {
            int y = 2;

            // 1. Hero Battery Card (clean, spacious, dot-matrix % + minimalist headphone art)
            RoundedCardPanel cardHero = new RoundedCardPanel();
            cardHero.Bounds = new Rectangle(0, y, cw, 118);
            page.Controls.Add(cardHero);

            _heroBatteryCanvas = new Panel();
            _heroBatteryCanvas.Bounds = new Rectangle(0, 0, cw, 118);
            _heroBatteryCanvas.BackColor = NothingTheme.BgCard;
            _heroBatteryCanvas.Paint += OnPaintHeroCard;
            cardHero.Controls.Add(_heroBatteryCanvas);

            _btnHeroConnect = new PillButton();
            _btnHeroConnect.Text = "Подключить";
            _btnHeroConnect.Font = NothingTheme.FontSmall;
            _btnHeroConnect.CornerRadius = 13;
            _btnHeroConnect.RedAccent = true;
            _btnHeroConnect.Bounds = new Rectangle(cw - 114, 16, 98, 26);
            _btnHeroConnect.Click += OnConnectButtonClick;
            _heroBatteryCanvas.Controls.Add(_btnHeroConnect);

            y += 130;

            // 2. Noise Control Card (3 minimalist Nothing tiles + contextual intensity bar)
            _cardAnc = new RoundedCardPanel();
            _cardAnc.Bounds = new Rectangle(0, y, cw, 152);
            page.Controls.Add(_cardAnc);

            AddMinimalCaption(_cardAnc, "УПРАВЛЕНИЕ ШУМОМ", 16, 14);

            int tw = (cw - 32 - 16) / 3;
            _tileAnc = new NothingModeTile { IconKind = 0, Text = "Шумодав", Bounds = new Rectangle(16, 38, tw, 66) };
            _tileTrans = new NothingModeTile { IconKind = 1, Text = "Прозрачн.", Bounds = new Rectangle(16 + tw + 8, 38, tw, 66) };
            _tileOff = new NothingModeTile { IconKind = 2, Text = "Выкл", Bounds = new Rectangle(16 + (tw + 8) * 2, 38, tw, 66) };
            _tileAnc.Click += delegate { SetAncFromUi(_lastAncStrength); };
            _tileTrans.Click += delegate { SetAncFromUi(AncMode.Transparency); };
            _tileOff.Click += delegate { SetAncFromUi(AncMode.Off); };
            _cardAnc.Controls.Add(_tileAnc);
            _cardAnc.Controls.Add(_tileTrans);
            _cardAnc.Controls.Add(_tileOff);

            _pnlAncLevels = new Panel();
            _pnlAncLevels.Bounds = new Rectangle(16, 112, cw - 32, 28);
            _pnlAncLevels.BackColor = NothingTheme.BgCard;
            _cardAnc.Controls.Add(_pnlAncLevels);

            int lw = (_pnlAncLevels.Width - 18) / 4;
            _btnAncLow = MakeSmallPill(_pnlAncLevels, "Низк", 0, 0, lw, 26, false);
            _btnAncMid = MakeSmallPill(_pnlAncLevels, "Сред", lw + 6, 0, lw, 26, false);
            _btnAncHigh = MakeSmallPill(_pnlAncLevels, "Высок", (lw + 6) * 2, 0, lw, 26, false);
            _btnAncAdapt = MakeSmallPill(_pnlAncLevels, "Авто", (lw + 6) * 3, 0, lw, 26, false);
            _btnAncLow.Click += delegate { SetAncFromUi(AncMode.Low); };
            _btnAncMid.Click += delegate { SetAncFromUi(AncMode.Mid); };
            _btnAncHigh.Click += delegate { SetAncFromUi(AncMode.High); };
            _btnAncAdapt.Click += delegate { SetAncFromUi(AncMode.Adaptive); };

            y += 164;

            // 3. Equalizer Quick Card
            _cardEqQuick = new RoundedCardPanel();
            _cardEqQuick.Bounds = new Rectangle(0, y, cw, 102);
            page.Controls.Add(_cardEqQuick);

            AddMinimalCaption(_cardEqQuick, "ЭКВАЛАЙЗЕР", 16, 14);

            _lblEqSummary = new Label();
            _lblEqSummary.Text = "Настроить →";
            _lblEqSummary.Font = NothingTheme.FontSmall;
            _lblEqSummary.ForeColor = NothingTheme.TextSecondary;
            _lblEqSummary.BackColor = NothingTheme.BgCard;
            _lblEqSummary.TextAlign = ContentAlignment.MiddleRight;
            _lblEqSummary.Cursor = Cursors.Hand;
            _lblEqSummary.Bounds = new Rectangle(cw - 140, 12, 124, 18);
            _lblEqSummary.Click += delegate { SetActivePage(1); };
            _cardEqQuick.Controls.Add(_lblEqSummary);

            string[] qNames = new string[] { "Баланс", "Голос", "ВЧ+", "Бас+" };
            SimpleEqPreset[] qMap = new SimpleEqPreset[]
            {
                SimpleEqPreset.Balanced, SimpleEqPreset.Voice, SimpleEqPreset.MoreTreble, SimpleEqPreset.MoreBass
            };
            _quickEqBtns = new PillButton[4];
            int qw = (cw - 32 - 18) / 4;
            for (int i = 0; i < 4; i++)
            {
                SimpleEqPreset pr = qMap[i];
                PillButton b = MakeSmallPill(_cardEqQuick, qNames[i], 16 + i * (qw + 6), 44, qw, 38, false);
                b.CornerRadius = 14;
                b.Click += delegate { SetSimplePresetFromUi(pr); };
                _quickEqBtns[i] = b;
            }

            y += 114;

            // 4. Spatial Audio Card (Concert / Cinema / Off)
            _cardSpatial = new RoundedCardPanel();
            _cardSpatial.Bounds = new Rectangle(0, y, cw, 92);
            page.Controls.Add(_cardSpatial);

            AddMinimalCaption(_cardSpatial, "ПРОСТРАНСТВЕННЫЙ ЗВУК", 16, 14);

            int sw3 = (cw - 32 - 14) / 3;
            _btnSpatialConcert = MakeSmallPill(_cardSpatial, "Концерт", 16, 40, sw3, 36, true);
            _btnSpatialCinema = MakeSmallPill(_cardSpatial, "Театр", 16 + sw3 + 7, 40, sw3, 36, true);
            _btnSpatialOff = MakeSmallPill(_cardSpatial, "Выкл", 16 + (sw3 + 7) * 2, 40, sw3, 36, false);
            _btnSpatialConcert.CornerRadius = 14;
            _btnSpatialCinema.CornerRadius = 14;
            _btnSpatialOff.CornerRadius = 14;
            _btnSpatialConcert.Click += delegate { SetSpatialFromUi(SpatialAudioMode.Concert); };
            _btnSpatialCinema.Click += delegate { SetSpatialFromUi(SpatialAudioMode.Cinema); };
            _btnSpatialOff.Click += delegate { SetSpatialFromUi(SpatialAudioMode.Off); };

            y += 104;

            // 5. High Quality Audio (AAC <-> LDAC) minimal 1-row card
            _cardLdac = new RoundedCardPanel();
            _cardLdac.Bounds = new Rectangle(0, y, cw, 68);
            page.Controls.Add(_cardLdac);

            Label lblLdac = new Label();
            lblLdac.Text = "Высокое качество (LDAC)";
            lblLdac.Font = NothingTheme.FontBodyBold;
            lblLdac.ForeColor = NothingTheme.TextPrimary;
            lblLdac.BackColor = NothingTheme.BgCard;
            lblLdac.Bounds = new Rectangle(16, 14, 240, 20);
            _cardLdac.Controls.Add(lblLdac);

            _lblLdacSub = new Label();
            _lblLdacSub.Text = "AAC · Стандартный режим";
            _lblLdacSub.Font = NothingTheme.FontSmall;
            _lblLdacSub.ForeColor = NothingTheme.TextSecondary;
            _lblLdacSub.BackColor = NothingTheme.BgCard;
            _lblLdacSub.Bounds = new Rectangle(16, 36, 268, 20);
            _cardLdac.Controls.Add(_lblLdacSub);

            _tglLdac = new NothingToggle();
            _tglLdac.Location = new Point(cw - 62, 21);
            _tglLdac.Toggled += OnLdacToggled;
            _cardLdac.Controls.Add(_tglLdac);
        }

        private void OnPaintHeroCard(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(NothingTheme.BgWindow);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rc = new RectangleF(0.5f, 0.5f, _heroBatteryCanvas.Width - 1.5f, _heroBatteryCanvas.Height - 1.5f);
            using (GraphicsPath p = NothingTheme.RoundedRectF(rc, 20f))
            using (SolidBrush b = new SolidBrush(NothingTheme.BgCard))
            using (Pen bp = new Pen(Color.FromArgb(36, 36, 42), 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(bp, p);
            }

            // Subtle minimalist headphone silhouette on left
            float hx = 22f, hy = 22f;
            using (Pen hp = new Pen(_connected ? NothingTheme.AccentWhite : NothingTheme.TextMuted, 2.8f))
            {
                hp.StartCap = LineCap.Round;
                hp.EndCap = LineCap.Round;
                g.DrawArc(hp, hx + 6, hy + 4, 46, 46, 185, 170);
            }
            using (SolidBrush cup = new SolidBrush(_connected ? NothingTheme.AccentWhite : NothingTheme.TextMuted))
            {
                using (GraphicsPath lc = NothingTheme.RoundedRectF(new RectangleF(hx + 2, hy + 28, 12, 26), 5f))
                    g.FillPath(cup, lc);
                using (GraphicsPath rc2 = NothingTheme.RoundedRectF(new RectangleF(hx + 44, hy + 28, 12, 26), 5f))
                    g.FillPath(cup, rc2);
            }
            // Signature Nothing red dot on right earcup
            using (SolidBrush rd = new SolidBrush(_connected ? NothingTheme.AccentRed : NothingTheme.TextMuted))
                g.FillEllipse(rd, hx + 47.5f, hy + 38f, 5f, 5f);

            // Big clean dot-matrix battery number!
            string batStr = (_connected && _battery >= 0) ? (_battery + "%") : (_connected ? "..." : "--%");
            Color batCol = (_connected && _battery >= 0)
                ? (_battery <= 15 ? NothingTheme.AccentRed : NothingTheme.AccentWhite)
                : NothingTheme.TextMuted;
            DotMatrixFont.Draw(g, batStr, 100, 20, 3.6f, 4.4f, batCol);

            // Status subtitle
            string sub = !_connected
                ? (string.IsNullOrEmpty(_statusMessage) ? "Не подключено" : _statusMessage)
                : (_battery >= 0
                    ? (_charging ? "Заряжается ⚡" : "Подключено") + (string.IsNullOrEmpty(_firmware) ? "" : " · " + _firmware)
                    : "Получение данных...");
            using (SolidBrush sb = new SolidBrush(NothingTheme.TextSecondary))
                g.DrawString(sub, NothingTheme.FontSmall, sb, 100, 62);

            // Sleek full-width thin Nothing battery bar at bottom of hero card
            RectangleF barTrack = new RectangleF(20, 94, _heroBatteryCanvas.Width - 40, 6);
            using (GraphicsPath tp = NothingTheme.RoundedRectF(barTrack, 3f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(36, 36, 42)))
                g.FillPath(tb, tp);

            if (_connected && _battery > 0)
            {
                float fw = barTrack.Width * Math.Max(0f, Math.Min(100f, _battery)) / 100f;
                Color fillCol = _charging ? NothingTheme.AccentAmber : (_battery <= 15 ? NothingTheme.AccentRed : NothingTheme.AccentWhite);
                using (GraphicsPath fp = NothingTheme.RoundedRectF(new RectangleF(barTrack.X, barTrack.Y, Math.Max(6f, fw), 6f), 3f))
                using (SolidBrush fb = new SolidBrush(fillCol))
                    g.FillPath(fb, fp);
            }
        }

        private void BuildEqPage(Panel page, int cw)
        {
            // Clean segmented mode toggle: Простой | Расширенный
            int sw = (cw - 8) / 2;
            _btnTabSimple = MakeSmallPill(page, "Простой", 0, 2, sw, 32, false);
            _btnTabAdvance = MakeSmallPill(page, "8-полосный", sw + 8, 2, sw, 32, true);
            _btnTabSimple.CornerRadius = 16;
            _btnTabAdvance.CornerRadius = 16;
            _btnTabSimple.Click += delegate { SwitchEqMode(false); };
            _btnTabAdvance.Click += delegate { SwitchEqMode(true); };

            // Simple EQ card
            _pnlSimpleEq = new RoundedCardPanel();
            _pnlSimpleEq.Bounds = new Rectangle(0, 46, cw, 344);
            page.Controls.Add(_pnlSimpleEq);
            BuildSimpleEqContent(_pnlSimpleEq, cw);

            // Advanced 8-Band EQ card
            _pnlAdvanceEq = new RoundedCardPanel();
            _pnlAdvanceEq.Bounds = new Rectangle(0, 46, cw, 344);
            _pnlAdvanceEq.Visible = false;
            page.Controls.Add(_pnlAdvanceEq);
            BuildAdvanceEqContent(_pnlAdvanceEq, cw);

            // Ultra Bass minimalist card at bottom of EQ page
            RoundedCardPanel cardBass = new RoundedCardPanel();
            cardBass.Bounds = new Rectangle(0, 402, cw, 82);
            page.Controls.Add(cardBass);

            AddMinimalCaption(cardBass, "ULTRA BASS", 16, 13);

            _tglBassBoost = new NothingToggle();
            _tglBassBoost.Location = new Point(cw - 62, 10);
            _tglBassBoost.Toggled += delegate { SetBassBoostFromUi(_tglBassBoost.Checked, _bassBoostLevel); };
            cardBass.Controls.Add(_tglBassBoost);

            _bassLevelBtns = new PillButton[5];
            int bw = (cw - 32 - 24) / 5;
            for (int i = 0; i < 5; i++)
            {
                int lvl = i + 1;
                PillButton b = MakeSmallPill(cardBass, lvl.ToString(), 16 + i * (bw + 6), 44, bw, 26, true);
                b.CornerRadius = 13;
                b.Click += delegate { SetBassBoostFromUi(true, lvl); };
                _bassLevelBtns[i] = b;
            }
        }

        private void BuildSimpleEqContent(Panel p, int cw)
        {
            AddMinimalCaption(p, "ПРЕСЕТЫ", 16, 14);

            string[] names = new string[] { "Баланс", "Голос", "ВЧ+", "Бас+", "Свой" };
            SimpleEqPreset[] presets = new SimpleEqPreset[]
            {
                SimpleEqPreset.Balanced, SimpleEqPreset.Voice, SimpleEqPreset.MoreTreble,
                SimpleEqPreset.MoreBass, SimpleEqPreset.Custom
            };
            _presetBtns = new PillButton[5];
            int bw = (cw - 32 - 20) / 5;
            for (int i = 0; i < 5; i++)
            {
                SimpleEqPreset pr = presets[i];
                PillButton b = MakeSmallPill(p, names[i], 16 + i * (bw + 5), 36, bw, 32, pr == SimpleEqPreset.Custom);
                b.CornerRadius = 14;
                b.Click += delegate { SetSimplePresetFromUi(pr); };
                _presetBtns[i] = b;
            }

            AddMinimalCaption(p, "СВОЯ НАСТРОЙКА", 16, 88);

            AddNothingSliderRow(p, "Низкие", "140 Гц", 114, cw, out _sldBass, out _lblBassVal, delegate
            {
                _sBass = _sldBass.Value;
                _lblBassVal.Text = FormatDb(_sBass);
                ScheduleSimpleCustomEqSend();
            });
            AddNothingSliderRow(p, "Средние", "980 Гц", 184, cw, out _sldMid, out _lblMidVal, delegate
            {
                _sMid = _sldMid.Value;
                _lblMidVal.Text = FormatDb(_sMid);
                ScheduleSimpleCustomEqSend();
            });
            AddNothingSliderRow(p, "Высокие", "3.5 кГц", 254, cw, out _sldTreble, out _lblTrebleVal, delegate
            {
                _sTreble = _sldTreble.Value;
                _lblTrebleVal.Text = FormatDb(_sTreble);
                ScheduleSimpleCustomEqSend();
            });
        }

        private void AddNothingSliderRow(Panel p, string name, string freqHint, int y, int cw, out NothingSlider sld, out Label valLbl, EventHandler onChange)
        {
            Label l = new Label();
            l.Text = name + "  ·  " + freqHint;
            l.Font = NothingTheme.FontBody;
            l.ForeColor = NothingTheme.TextPrimary;
            l.BackColor = NothingTheme.BgCard;
            l.Bounds = new Rectangle(16, y, 220, 20);
            p.Controls.Add(l);

            valLbl = new Label();
            valLbl.Text = "0 дБ";
            valLbl.Font = NothingTheme.FontMono;
            valLbl.ForeColor = NothingTheme.TextSecondary;
            valLbl.BackColor = NothingTheme.BgCard;
            valLbl.TextAlign = ContentAlignment.MiddleRight;
            valLbl.Bounds = new Rectangle(cw - 86, y, 70, 20);
            p.Controls.Add(valLbl);

            sld = new NothingSlider();
            sld.Minimum = -6;
            sld.Maximum = 6;
            sld.RedFill = true;
            sld.Bounds = new Rectangle(12, y + 24, cw - 24, 24);
            sld.ValueChanged += onChange;
            p.Controls.Add(sld);
        }

        private void BuildAdvanceEqContent(Panel p, int cw)
        {
            _eqGraph = new EqGraphControl();
            _eqGraph.Bounds = new Rectangle(12, 12, cw - 24, 134);
            _eqGraph.Bands = _bands8;
            _eqGraph.SelectedBandChanged += delegate { SyncSelectedBandControls(); };
            _eqGraph.BandsEditing += delegate { SyncSelectedBandControls(); };
            _eqGraph.BandsCommitted += delegate { ScheduleAdvanceEqSend(); };
            p.Controls.Add(_eqGraph);

            // 8 circular Nothing band pills
            _bandBtns = new PillButton[8];
            int bw = (cw - 24 - 28) / 8;
            for (int i = 0; i < 8; i++)
            {
                int idx = i;
                PillButton b = MakeSmallPill(p, (i + 1).ToString(), 12 + i * (bw + 4), 154, bw, 24, true);
                b.CornerRadius = 12;
                b.Font = new Font("Consolas", 8f, FontStyle.Bold);
                b.Click += delegate { _eqGraph.SelectedIndex = idx; SyncSelectedBandControls(); };
                _bandBtns[i] = b;
            }

            // 3 sleek NothingSliders for selected band
            AddMiniNothingSlider(p, "Усиление", 188, cw, -60, 60, true, out _sldBandGain, out _lblBandGain, delegate
            {
                if (_updatingUi) return;
                _bands8[_eqGraph.SelectedIndex].Gain = _sldBandGain.Value / 10f;
                _eqGraph.Invalidate();
                SyncSelectedBandControls();
                ScheduleAdvanceEqSend();
            });
            AddMiniNothingSlider(p, "Частота", 228, cw, 20, 99, false, out _sldBandFreq, out _lblBandFreq, delegate
            {
                if (_updatingUi) return;
                _bands8[_eqGraph.SelectedIndex].Frequency = _sldBandFreq.Value;
                _eqGraph.Invalidate();
                SyncSelectedBandControls();
                ScheduleAdvanceEqSend();
            });
            AddMiniNothingSlider(p, "Добротн. (Q)", 268, cw, 40, 500, false, out _sldBandQ, out _lblBandQ, delegate
            {
                if (_updatingUi) return;
                _bands8[_eqGraph.SelectedIndex].Q = _sldBandQ.Value / 100f;
                _eqGraph.Invalidate();
                SyncSelectedBandControls();
                ScheduleAdvanceEqSend();
            });

            PillButton btnReset = MakeSmallPill(p, "Сбросить", 14, 308, 108, 26, false);
            btnReset.CornerRadius = 13;
            btnReset.Click += delegate
            {
                _bands8 = NothingProtocol.CreateDefault8Bands();
                _eqGraph.Bands = _bands8;
                SyncSelectedBandControls();
                SendAdvanceEqNow();
            };

            PillButton btnApply = MakeSmallPill(p, "Применить", cw - 134, 308, 120, 26, true);
            btnApply.Active = true;
            btnApply.CornerRadius = 13;
            btnApply.Click += delegate { SendAdvanceEqNow(); };

            SyncSelectedBandControls();
        }

        private void AddMiniNothingSlider(Panel p, string title, int y, int cw, int min, int max, bool red,
            out NothingSlider sld, out Label valLbl, EventHandler onChange)
        {
            Label l = new Label();
            l.Text = title;
            l.Font = NothingTheme.FontSmall;
            l.ForeColor = NothingTheme.TextSecondary;
            l.BackColor = NothingTheme.BgCard;
            l.Bounds = new Rectangle(16, y, 100, 16);
            p.Controls.Add(l);

            valLbl = new Label();
            valLbl.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            valLbl.ForeColor = NothingTheme.TextPrimary;
            valLbl.BackColor = NothingTheme.BgCard;
            valLbl.TextAlign = ContentAlignment.MiddleRight;
            valLbl.Bounds = new Rectangle(cw - 96, y, 80, 16);
            p.Controls.Add(valLbl);

            sld = new NothingSlider();
            sld.Minimum = min;
            sld.Maximum = max;
            sld.RedFill = red;
            sld.Bounds = new Rectangle(12, y + 16, cw - 24, 20);
            sld.ValueChanged += onChange;
            p.Controls.Add(sld);
        }

        private void BuildSettingsPage(Panel page, int cw)
        {
            // Device selection card
            RoundedCardPanel cardDev = new RoundedCardPanel();
            cardDev.Bounds = new Rectangle(0, 2, cw, 118);
            page.Controls.Add(cardDev);

            AddMinimalCaption(cardDev, "УСТРОЙСТВО BLUETOOTH", 16, 14);

            _cmbDevices = new ComboBox();
            _cmbDevices.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDevices.BackColor = NothingTheme.BgPill;
            _cmbDevices.ForeColor = NothingTheme.TextPrimary;
            _cmbDevices.FlatStyle = FlatStyle.Flat;
            _cmbDevices.Font = NothingTheme.FontSmall;
            _cmbDevices.Bounds = new Rectangle(16, 38, cw - 68, 24);
            cardDev.Controls.Add(_cmbDevices);

            _btnRefresh = MakeSmallPill(cardDev, "↻", cw - 46, 37, 30, 26, false);
            _btnRefresh.CornerRadius = 10;
            _btnRefresh.Click += delegate { RefreshDeviceList(); };

            _btnSettingsConnect = MakeSmallPill(cardDev, "Подключить", 16, 74, cw - 32, 30, true);
            _btnSettingsConnect.CornerRadius = 15;
            _btnSettingsConnect.Click += OnConnectButtonClick;

            // Preferences card
            RoundedCardPanel cardPref = new RoundedCardPanel();
            cardPref.Bounds = new Rectangle(0, 132, cw, 178);
            page.Controls.Add(cardPref);

            AddMinimalCaption(cardPref, "НАСТРОЙКИ  ·  CTRL+ALT+N = ANC", 16, 14);

            Label l1 = new Label { Text = "Заряд на панели задач", Font = NothingTheme.FontBody, ForeColor = NothingTheme.TextPrimary, BackColor = NothingTheme.BgCard, Bounds = new Rectangle(16, 42, 220, 22) };
            cardPref.Controls.Add(l1);
            _tglTaskbarWidget = new NothingToggle { Checked = _settings.ShowTaskbarWidget, Location = new Point(cw - 62, 39) };
            _tglTaskbarWidget.Toggled += delegate
            {
                _settings.ShowTaskbarWidget = _tglTaskbarWidget.Checked;
                _settings.Save();
                if (_settings.ShowTaskbarWidget) _widget.Show(); else _widget.Hide();
            };
            cardPref.Controls.Add(_tglTaskbarWidget);

            Label l2 = new Label { Text = "Автозапуск при подключении", Font = NothingTheme.FontBody, ForeColor = NothingTheme.TextPrimary, BackColor = NothingTheme.BgCard, Bounds = new Rectangle(16, 78, 220, 22) };
            cardPref.Controls.Add(l2);
            _tglAutoStart = new NothingToggle { Checked = AppSettings.IsAutoStartEnabled(), Location = new Point(cw - 62, 75) };
            _tglAutoStart.Toggled += delegate { AppSettings.SetAutoStart(_tglAutoStart.Checked, Application.ExecutablePath); };
            cardPref.Controls.Add(_tglAutoStart);

            PillButton btnResetPos = MakeSmallPill(cardPref, "Сбросить плашку", 16, 114, (cw - 40) / 2, 28, false);
            btnResetPos.CornerRadius = 14;
            btnResetPos.Click += delegate
            {
                _widget.SnapToDefaultTaskbarPosition();
                _settings.WidgetX = -1;
                _settings.WidgetY = -1;
                _settings.Save();
            };

            PillButton btnExitApp = MakeSmallPill(cardPref, "Выход", 24 + (cw - 40) / 2, 114, (cw - 40) / 2, 28, true);
            btnExitApp.Active = true;
            btnExitApp.CornerRadius = 14;
            btnExitApp.Click += delegate { _reallyExit = true; Close(); };

            Label lHot = new Label { Text = "Горячая клавиша Ctrl+Alt+N переключает Шумодав / Прозрачность / Выкл", Font = new Font("Segoe UI", 7.6f), ForeColor = NothingTheme.TextMuted, BackColor = NothingTheme.BgCard, Bounds = new Rectangle(16, 150, cw - 32, 18) };
            cardPref.Controls.Add(lHot);

            // Diagnostic protocol log card (hidden away cleanly in Settings!)
            RoundedCardPanel cardLog = new RoundedCardPanel();
            cardLog.Bounds = new Rectangle(0, 322, cw, 240);
            page.Controls.Add(cardLog);

            AddMinimalCaption(cardLog, "ЛОГ ПРОТОКОЛА", 16, 12);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BackColor = Color.FromArgb(10, 10, 12);
            _txtLog.ForeColor = Color.FromArgb(170, 215, 175);
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.Font = new Font("Consolas", 7.8f);
            _txtLog.Bounds = new Rectangle(14, 34, cw - 28, 194);
            cardLog.Controls.Add(_txtLog);
        }

        private void SetActivePage(int idx)
        {
            _activePage = idx;
            _pageHome.Visible = (idx == 0);
            _pageEq.Visible = (idx == 1);
            _pageSettings.Visible = (idx == 2);
            _navHome.Active = (idx == 0);
            _navEq.Active = (idx == 1);
            _btnGear.Active = (idx == 2);
            _btnGear.RedAccent = (idx == 2);
        }

        private void AddMinimalCaption(Control parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = NothingTheme.FontSection;
            l.ForeColor = NothingTheme.TextMuted;
            l.BackColor = NothingTheme.BgCard;
            l.Bounds = new Rectangle(x, y, 220, 15);
            parent.Controls.Add(l);
        }

        private PillButton MakeSmallPill(Control parent, string text, int x, int y, int w, int h, bool redAccent)
        {
            PillButton b = new PillButton();
            b.Text = text;
            b.Font = NothingTheme.FontSmall;
            b.Bounds = new Rectangle(x, y, w, h);
            b.RedAccent = redAccent;
            parent.Controls.Add(b);
            return b;
        }

        private void SyncSelectedBandControls()
        {
            _updatingUi = true;
            int idx = _eqGraph.SelectedIndex;
            EqBand b = _bands8[idx];
            for (int i = 0; i < _bandBtns.Length; i++) _bandBtns[i].Active = (i == idx);

            _sldBandGain.Value = Math.Max(-60, Math.Min(60, (int)Math.Round(b.Gain * 10f)));
            _lblBandGain.Text = string.Format(CultureInfo.InvariantCulture, "{0:+0.0;-0.0;0.0} дБ", b.Gain);

            int minF = (int)Math.Round(b.MinFreq);
            int maxF = (int)Math.Round(b.MaxFreq);
            _sldBandFreq.Minimum = minF;
            _sldBandFreq.Maximum = maxF;
            _sldBandFreq.Value = Math.Max(minF, Math.Min(maxF, (int)Math.Round(b.Frequency)));
            _lblBandFreq.Text = b.Frequency >= 1000f
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} кГц", b.Frequency / 1000f)
                : string.Format("{0} Гц", (int)Math.Round(b.Frequency));

            _sldBandQ.Value = Math.Max(40, Math.Min(500, (int)Math.Round(b.Q * 100f)));
            _lblBandQ.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.00}", b.Q);
            _updatingUi = false;
        }

        private void PositionPopupNearTaskbar()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 14, wa.Bottom - Height - 12);
        }

        private void TogglePopupWindow()
        {
            if (Visible && WindowState != FormWindowState.Minimized) Hide();
            else ShowPopupWindow();
        }

        public void ShowPopupWindow()
        {
            PositionPopupNearTaskbar();
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // ---- Bluetooth & Auto-Watch ----

        private void RefreshDeviceList()
        {
            _devices = RfcommNothingClient.GetPairedDevices();
            _cmbDevices.Items.Clear();
            int selIdx = -1;
            for (int i = 0; i < _devices.Count; i++)
            {
                _cmbDevices.Items.Add(_devices[i]);
                if (!string.IsNullOrEmpty(_settings.LastMac) &&
                    _devices[i].MacString.Equals(_settings.LastMac, StringComparison.OrdinalIgnoreCase))
                    selIdx = i;
                else if (selIdx < 0 && _devices[i].LooksLikeNothing)
                    selIdx = i;
            }
            if (selIdx >= 0) _cmbDevices.SelectedIndex = selIdx;
            else if (_cmbDevices.Items.Count > 0) _cmbDevices.SelectedIndex = 0;
        }

        private BtDeviceInfo GetPreferredNothingDevice()
        {
            if (_devices == null || _devices.Count == 0) RefreshDeviceList();
            if (_cmbDevices.SelectedIndex >= 0 && _cmbDevices.SelectedIndex < _devices.Count)
            {
                BtDeviceInfo sel = _devices[_cmbDevices.SelectedIndex];
                if (sel.LooksLikeNothing || sel.MacString.Equals(_settings.LastMac, StringComparison.OrdinalIgnoreCase))
                    return sel;
            }
            for (int i = 0; i < _devices.Count; i++)
            {
                if (!string.IsNullOrEmpty(_settings.LastMac) &&
                    _devices[i].MacString.Equals(_settings.LastMac, StringComparison.OrdinalIgnoreCase))
                    return _devices[i];
            }
            for (int i = 0; i < _devices.Count; i++)
            {
                if (_devices[i].LooksLikeNothing) return _devices[i];
            }
            return null;
        }

        private void OnBluetoothWatchTick(object sender, EventArgs e)
        {
            if (_isReconnectingAfterLdac || _connectInProgress) return;
            BtDeviceInfo dev = GetPreferredNothingDevice();
            if (dev == null)
            {
                RefreshDeviceList();
                dev = GetPreferredNothingDevice();
                if (dev == null) return;
            }

            bool osConnected = RfcommNothingClient.IsDeviceOsConnected(dev.Address);
            if (osConnected && !_lastOsConnected)
            {
                _lastOsConnected = true;
                _userDisconnected = false;
                OnLogMessage(DateTime.Now.ToString("HH:mm:ss") + " Обнаружено подключение " + dev.Name + " — автозапуск!");
                ConnectToDeviceAsync(dev, true);
            }
            else if (osConnected && !_bt.IsConnected && !_userDisconnected)
            {
                if ((DateTime.Now - _lastAutoAttempt).TotalSeconds >= 30)
                    ConnectToDeviceAsync(dev, false);
            }
            else if (!osConnected && _lastOsConnected)
            {
                _lastOsConnected = false;
                // Do not forcibly drop an active RFCOMM socket if Windows misreports fConnected;
                // RxLoop will detect genuine RFCOMM disconnection automatically.
                if (!_bt.IsConnected && _watchMode && _widget.Visible) _widget.Hide();
            }
        }

        private void TryAutoConnect()
        {
            if (_bt.IsConnected) return;
            BtDeviceInfo target = GetPreferredNothingDevice();
            if (target != null)
            {
                _userDisconnected = false;
                ConnectToDeviceAsync(target, false);
            }
        }

        private void OnConnectButtonClick(object sender, EventArgs e)
        {
            if (_bt.IsConnected)
            {
                _userDisconnected = true;
                _bt.Disconnect();
                return;
            }
            BtDeviceInfo target = null;
            if (_cmbDevices.SelectedIndex >= 0 && _cmbDevices.SelectedIndex < _devices.Count)
                target = _devices[_cmbDevices.SelectedIndex];
            else
                target = GetPreferredNothingDevice();

            if (target == null)
            {
                MessageBox.Show("Сначала подключите Nothing Headphone (a) в настройках Bluetooth Windows.",
                    "Нет устройства", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _userDisconnected = false;
            ConnectToDeviceAsync(target, false);
        }

        private void ConnectToDeviceAsync(BtDeviceInfo dev, bool autoShowOnConnect)
        {
            if (_connectInProgress) return;
            _connectInProgress = true;
            _lastAutoAttempt = DateTime.Now;
            _statusMessage = "Подключение к " + dev.Name + "...";
            _btnHeroConnect.Enabled = false;
            _btnHeroConnect.Text = "Поиск...";
            _heroBatteryCanvas.Invalidate();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                bool ok = _bt.Connect(dev.Address, dev.Name, out err);
                if (ok)
                {
                    _settings.LastMac = dev.MacString;
                    _settings.LastName = dev.Name;
                    _settings.Save();
                }
                SafeUi(delegate
                {
                    _connectInProgress = false;
                    _lastAutoAttempt = DateTime.Now;
                    _btnHeroConnect.Enabled = true;
                    if (ok)
                    {
                        _statusMessage = "Подключено";
                        if (_settings.ShowTaskbarWidget && !_widget.Visible) _widget.Show();
                        if (autoShowOnConnect) ShowPopupWindow();
                    }
                    else
                    {
                        _statusMessage = string.IsNullOrEmpty(err) ? "Ошибка подключения" : err;
                    }
                    UpdateUiState();
                });
            });
        }

        // ---- Commands ----

        private void SetAncFromUi(AncMode mode)
        {
            if (mode == AncMode.High || mode == AncMode.Mid || mode == AncMode.Low || mode == AncMode.Adaptive)
            {
                _lastAncStrength = mode;
                _settings.LastAncLevel = (byte)mode;
                _settings.Save();
            }
            _ancMode = mode;
            UpdateUiState();
            if (_bt.IsConnected)
                _bt.SendCommand(NothingProtocol.CMD_SET_ANC, NothingProtocol.BuildSetAncPayload(mode));
        }

        private void SwitchEqMode(bool advanced)
        {
            _advanceEqEnabled = advanced;
            UpdateUiState();
            if (!_bt.IsConnected) return;

            _bt.SendCommand(NothingProtocol.CMD_SET_ADVANCE_EQ_MODE,
                NothingProtocol.BuildSetAdvanceEqModePayload(advanced));
            if (advanced) ScheduleAdvanceEqSend();
            else _bt.SendCommand(NothingProtocol.CMD_SET_EQ_MODE, NothingProtocol.BuildSetEqModePayload(_simplePreset));
        }

        private void SetSimplePresetFromUi(SimpleEqPreset preset)
        {
            _advanceEqEnabled = false;
            _simplePreset = preset;
            UpdateUiState();
            if (!_bt.IsConnected) return;

            _bt.SendCommand(NothingProtocol.CMD_SET_ADVANCE_EQ_MODE, NothingProtocol.BuildSetAdvanceEqModePayload(false));
            _bt.SendCommand(NothingProtocol.CMD_SET_EQ_MODE, NothingProtocol.BuildSetEqModePayload(preset));
            if (preset == SimpleEqPreset.Custom) SendSimpleCustomEqNow();
        }

        private void ScheduleSimpleCustomEqSend()
        {
            _advanceEqEnabled = false;
            _simplePreset = SimpleEqPreset.Custom;
            _settings.SimpleBass = _sBass;
            _settings.SimpleMid = _sMid;
            _settings.SimpleTreble = _sTreble;
            _settings.Save();
            UpdateUiState();

            _pendingDebounceAction = SendSimpleCustomEqNow;
            _debounceEqTimer.Stop();
            _debounceEqTimer.Start();
        }

        private void SendSimpleCustomEqNow()
        {
            if (!_bt.IsConnected) return;
            _bt.SendCommand(NothingProtocol.CMD_SET_ADVANCE_EQ_MODE, NothingProtocol.BuildSetAdvanceEqModePayload(false));
            _bt.SendCommand(NothingProtocol.CMD_SET_EQ_MODE, NothingProtocol.BuildSetEqModePayload(SimpleEqPreset.Custom));
            _bt.SendCommand(NothingProtocol.CMD_SET_SIMPLE_CUSTOM_EQ, NothingProtocol.BuildSetSimpleCustomEqPayload(_sBass, _sMid, _sTreble));
        }

        private void ScheduleAdvanceEqSend()
        {
            SaveBandsToSettings();
            _pendingDebounceAction = SendAdvanceEqNow;
            _debounceEqTimer.Stop();
            _debounceEqTimer.Start();
        }

        private void SendAdvanceEqNow()
        {
            SaveBandsToSettings();
            if (!_bt.IsConnected) return;
            _advanceEqEnabled = true;
            UpdateUiState();
            _bt.SendCommand(NothingProtocol.CMD_SET_ADVANCE_EQ_MODE, NothingProtocol.BuildSetAdvanceEqModePayload(true));
            _bt.SendCommand(NothingProtocol.CMD_SET_ADVANCE_EQ_VALUE, NothingProtocol.BuildSetAdvanceEqValuePayload(0, _bands8));
        }

        private void SaveBandsToSettings()
        {
            for (int i = 0; i < _bands8.Length && i < _settings.Saved8Bands.Length; i++)
                _settings.Saved8Bands[i] = _bands8[i].Clone();
            _settings.Save();
        }

        private void SetBassBoostFromUi(bool enable, int level)
        {
            _bassBoostEnabled = enable;
            _bassBoostLevel = level;
            UpdateUiState();
            if (_bt.IsConnected)
                _bt.SendCommand(NothingProtocol.CMD_SET_BASS_BOOST, NothingProtocol.BuildSetBassBoostPayload(enable, level));
        }

        private void SetSpatialFromUi(SpatialAudioMode mode)
        {
            _spatialMode = mode;
            UpdateUiState();
            if (_bt.IsConnected)
                _bt.SendCommand(NothingProtocol.CMD_SET_SPATIAL_AUDIO, NothingProtocol.BuildSetSpatialAudioPayload(mode));
        }

        private void OnLdacToggled(object sender, EventArgs e)
        {
            bool targetLdac = _tglLdac.Checked;
            if (!_bt.IsConnected) { _tglLdac.Checked = _ldacEnabled; return; }

            _ldacEnabled = targetLdac;
            _isReconnectingAfterLdac = true;
            _lblLdacSub.Text = targetLdac ? "Переключение на LDAC... Перезагрузка" : "Переключение на AAC... Перезагрузка";
            _bt.SendCommand(NothingProtocol.CMD_SET_LHDC_LDAC, NothingProtocol.BuildSetLdacPayload(targetLdac));

            ulong addr = _bt.ConnectedAddress;
            string name = _bt.ConnectedName;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(5500);
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    if (_bt.IsConnected) break;
                    string err;
                    if (_bt.Connect(addr, name, out err)) break;
                    Thread.Sleep(3000);
                }
                _isReconnectingAfterLdac = false;
                SafeUi(UpdateUiState);
            });
        }

        // ---- Incoming Packets (with exact Message.getRequestCmd = cmd | 0x8000!) ----

        private void OnPacketReceived(NothingPacket pkt)
        {
            SafeUi(delegate
            {
                // Official Nothing protocol: device replies have bit 15 (0x8000) cleared (e.g. 0xC007 -> 0x4007)
                ushort reqCmd = (ushort)(pkt.Command | 0x8000);

                switch (reqCmd)
                {
                    case NothingProtocol.CMD_GET_BATTERY:
                    case NothingProtocol.CMD_EVENT_BATTERY:
                        BatteryInfo bi = NothingProtocol.ParseBattery(pkt.Payload);
                        if (bi.Level >= 0)
                        {
                            _battery = bi.Level;
                            _charging = bi.IsCharging;
                        }
                        break;

                    case NothingProtocol.CMD_GET_ANC:
                    case NothingProtocol.CMD_EVENT_ANC_CHANGED:
                        AncMode m = NothingProtocol.ParseAnc(pkt.Payload);
                        if (m != AncMode.Unknown)
                        {
                            _ancMode = m;
                            if (m == AncMode.High || m == AncMode.Mid || m == AncMode.Low || m == AncMode.Adaptive)
                                _lastAncStrength = m;
                        }
                        break;

                    case NothingProtocol.CMD_GET_EQ_MODE:
                        _simplePreset = NothingProtocol.ParseEqMode(pkt.Payload);
                        break;

                    case NothingProtocol.CMD_GET_SIMPLE_CUSTOM_EQ:
                        float b, mid, t;
                        if (NothingProtocol.ParseSimpleCustomEq(pkt.Payload, out b, out mid, out t))
                        {
                            _sBass = b; _sMid = mid; _sTreble = t;
                        }
                        break;

                    case NothingProtocol.CMD_GET_ADVANCE_EQ_MODE:
                        _advanceEqEnabled = NothingProtocol.ParseAdvanceEqMode(pkt.Payload);
                        break;

                    case NothingProtocol.CMD_GET_ADVANCE_EQ_VALUE:
                        EqBand[] parsed8 = NothingProtocol.ParseAdvanceEqValue(pkt.Payload);
                        if (parsed8 != null && parsed8.Length == 8)
                        {
                            _bands8 = parsed8;
                            _eqGraph.Bands = _bands8;
                            SyncSelectedBandControls();
                        }
                        break;

                    case NothingProtocol.CMD_GET_BASS_BOOST:
                        bool bbEn; int bbLvl;
                        if (NothingProtocol.ParseBassBoost(pkt.Payload, out bbEn, out bbLvl))
                        {
                            _bassBoostEnabled = bbEn;
                            _bassBoostLevel = bbLvl;
                        }
                        break;

                    case NothingProtocol.CMD_GET_SPATIAL_AUDIO:
                        _spatialMode = NothingProtocol.ParseSpatialAudio(pkt.Payload);
                        break;

                    case NothingProtocol.CMD_GET_LHDC_LDAC:
                        _ldacEnabled = NothingProtocol.ParseLdacEnabled(pkt.Payload);
                        break;

                    case NothingProtocol.CMD_GET_FIRMWARE:
                        string fw = NothingProtocol.ParseAsciiString(pkt.Payload);
                        if (!string.IsNullOrEmpty(fw)) _firmware = fw;
                        break;
                }
                UpdateUiState();
            });
        }

        private void OnConnectionChanged(bool connected, string msg)
        {
            SafeUi(delegate
            {
                _connected = connected;
                _statusMessage = msg;
                if (!connected) { _battery = -1; _charging = false; }
                UpdateUiState();
            });
        }

        private void OnLogMessage(string line)
        {
            SafeUi(delegate
            {
                if (_txtLog == null || _txtLog.IsDisposed) return;
                if (_txtLog.TextLength > 16000) _txtLog.Text = _txtLog.Text.Substring(8000);
                _txtLog.AppendText(line + Environment.NewLine);
            });
        }

        private void UpdateUiState()
        {
            _updatingUi = true;

            _navHome.Active = (_activePage == 0);
            _navEq.Active = (_activePage == 1);
            _btnGear.Active = (_activePage == 2);
            _btnGear.RedAccent = (_activePage == 2);

            _btnHeroConnect.Text = _connected ? "Отключить" : "Подключить";
            _btnHeroConnect.Active = !_connected;
            _btnHeroConnect.RedAccent = !_connected;
            _btnSettingsConnect.Text = _connected ? "Отключить" : "Подключить";
            _btnSettingsConnect.Active = !_connected;

            _pnlHeader.Invalidate();
            _heroBatteryCanvas.Invalidate();

            // ANC tiles & contextual intensity bar (clean: hide intensity when Off/Transparency)
            bool isAnc = (_ancMode == AncMode.High || _ancMode == AncMode.Mid ||
                          _ancMode == AncMode.Low || _ancMode == AncMode.Adaptive);
            _tileAnc.Active = isAnc;
            _tileTrans.Active = (_ancMode == AncMode.Transparency);
            _tileOff.Active = (_ancMode == AncMode.Off);

            _pnlAncLevels.Visible = isAnc;
            _btnAncLow.Active = (_ancMode == AncMode.Low);
            _btnAncMid.Active = (_ancMode == AncMode.Mid);
            _btnAncHigh.Active = (_ancMode == AncMode.High);
            _btnAncAdapt.Active = (_ancMode == AncMode.Adaptive);

            // Smoothly tighten home cards when ANC intensity row is hidden
            int ancH = isAnc ? 150 : 116;
            if (_cardAnc.Height != ancH)
            {
                _cardAnc.Height = ancH;
                _cardEqQuick.Top = _cardAnc.Bottom + 12;
                _cardSpatial.Top = _cardEqQuick.Bottom + 12;
                _cardLdac.Top = _cardSpatial.Bottom + 12;
            }

            // Spatial Audio pills
            _btnSpatialConcert.Active = (_spatialMode == SpatialAudioMode.Concert);
            _btnSpatialCinema.Active = (_spatialMode == SpatialAudioMode.Cinema);
            _btnSpatialOff.Active = (_spatialMode == SpatialAudioMode.Off);

            // EQ quick & full state
            _btnTabSimple.Active = !_advanceEqEnabled;
            _btnTabAdvance.Active = _advanceEqEnabled;
            _pnlSimpleEq.Visible = !_advanceEqEnabled;
            _pnlAdvanceEq.Visible = _advanceEqEnabled;

            _lblEqSummary.Text = _advanceEqEnabled ? "8-полосный →" : "Настроить →";

            SimpleEqPreset[] prMap = new SimpleEqPreset[]
            {
                SimpleEqPreset.Balanced, SimpleEqPreset.Voice, SimpleEqPreset.MoreTreble,
                SimpleEqPreset.MoreBass, SimpleEqPreset.Custom
            };
            for (int i = 0; i < _presetBtns.Length; i++)
                _presetBtns[i].Active = (!_advanceEqEnabled && _simplePreset == prMap[i]);
            for (int i = 0; i < _quickEqBtns.Length; i++)
                _quickEqBtns[i].Active = (!_advanceEqEnabled && _simplePreset == prMap[i]);

            _sldBass.Value = ClampInt((int)Math.Round(_sBass), -6, 6);
            _sldMid.Value = ClampInt((int)Math.Round(_sMid), -6, 6);
            _sldTreble.Value = ClampInt((int)Math.Round(_sTreble), -6, 6);
            _lblBassVal.Text = FormatDb(_sBass);
            _lblMidVal.Text = FormatDb(_sMid);
            _lblTrebleVal.Text = FormatDb(_sTreble);

            _tglBassBoost.Checked = _bassBoostEnabled;
            for (int i = 0; i < _bassLevelBtns.Length; i++)
                _bassLevelBtns[i].Active = (_bassBoostEnabled && _bassBoostLevel == (i + 1));

            _tglLdac.Checked = _ldacEnabled;
            if (!_isReconnectingAfterLdac)
                _lblLdacSub.Text = _ldacEnabled ? "LDAC · Hi-Res Audio" : "AAC · Стандартный режим";

            // Taskbar widget + tray icon
            _widget.UpdateState(_connected, _battery, _charging, _ancMode, _ldacEnabled);

            Icon oldTray = _trayIcon.Icon;
            Icon newIcon = NothingTheme.CreateBatteryIcon(_battery, _charging, _connected);
            _trayIcon.Icon = newIcon;
            Icon = newIcon;
            if (oldTray != null) oldTray.Dispose();

            _trayIcon.Text = _connected && _battery >= 0
                ? string.Format("Nothing Headphone (a): {0}%{1}", _battery, _charging ? " ⚡" : "")
                : "Nothing Headphone (a)";

            _updatingUi = false;
        }

        private static string FormatDb(float db)
        {
            int v = (int)Math.Round(db);
            return (v > 0 ? "+" : "") + v + " дБ";
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private void SafeUi(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(action); } catch { } }
            else action();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            try { UnregisterHotKey(Handle, HOTKEY_ID_ANC); } catch { }
            _pollTimer.Stop();
            _btWatchTimer.Stop();
            _debounceEqTimer.Stop();
            _bt.Dispose();
            _widget.Close();
            _widget.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            base.OnFormClosing(e);
            Application.Exit();
        }
    }
}
