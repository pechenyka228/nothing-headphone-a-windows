using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NothingHeadphoneA.Protocol;

namespace NothingHeadphoneA.UI
{
    public class TaskbarBatteryWidget : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private int _battery = -1;
        private bool _charging;
        private bool _connected;
        private AncMode _anc = AncMode.Unknown;
        private bool _hover;
        private bool _dragging;
        private bool _didDrag;
        private Point _dragStartScreen;
        private Point _dragStartLoc;
        private float _dpiScale = 1f;
        private System.Windows.Forms.Timer _zOrderTimer;

        public event Action Clicked;
        public event Action<Point> PositionChangedByUser;

        public TaskbarBatteryWidget(ContextMenuStrip menu)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(1, 1, 2);
            TransparencyKey = Color.FromArgb(1, 1, 2);
            Cursor = Cursors.Hand;
            ContextMenuStrip = menu;

            using (Graphics g = CreateGraphics())
                _dpiScale = Math.Max(1f, g.DpiX / 96f);

            // Ultra-minimalist compact pill sized cleanly for current Windows DPI
            Size = new Size((int)Math.Round(74 * _dpiScale), (int)Math.Round(28 * _dpiScale));

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _zOrderTimer = new System.Windows.Forms.Timer();
            _zOrderTimer.Interval = 800;
            _zOrderTimer.Tick += delegate { EnsureOnTopOfTaskbar(); };
            _zOrderTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public void UpdateState(bool connected, int battery, bool charging, AncMode anc, bool ldac)
        {
            _connected = connected;
            _battery = battery;
            _charging = charging;
            _anc = anc;
            Invalidate();
        }

        public void SnapToDefaultTaskbarPosition()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            if (taskbar != IntPtr.Zero)
            {
                RECT tbRect;
                if (GetWindowRect(taskbar, out tbRect))
                {
                    int tbH = tbRect.Bottom - tbRect.Top;
                    int y = tbRect.Top + Math.Max(2, (tbH - Height) / 2);
                    int x = tbRect.Right - Width - (int)Math.Round(250 * _dpiScale);

                    IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                    if (tray != IntPtr.Zero)
                    {
                        RECT trayRect;
                        if (GetWindowRect(tray, out trayRect) && trayRect.Left > tbRect.Left + Width + 12)
                            x = trayRect.Left - Width - (int)Math.Round(8 * _dpiScale);
                    }

                    if (x < screen.Left + 8) x = screen.Right - Width - 16;
                    Location = new Point(x, y);
                    return;
                }
            }
            Location = new Point(screen.Right - Width - 250, screen.Bottom - Height - 8);
        }

        public void ClampToScreen()
        {
            Rectangle virt = SystemInformation.VirtualScreen;
            int x = Math.Max(virt.Left, Math.Min(virt.Right - Width, Left));
            int y = Math.Max(virt.Top, Math.Min(virt.Bottom - Height, Top));
            Location = new Point(x, y);
        }

        private bool IsFullscreenAppActive()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == Handle) return false;
                IntPtr tb = FindWindow("Shell_TrayWnd", null);
                if (fg == tb) return false;
                RECT r;
                if (!GetWindowRect(fg, out r)) return false;
                Rectangle scr = Screen.FromHandle(fg).Bounds;
                return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
            }
            catch { return false; }
        }

        private void EnsureOnTopOfTaskbar()
        {
            if (!Visible || IsDisposed) return;
            if (IsFullscreenAppActive())
            {
                if (Opacity > 0.01) Opacity = 0.0;
                return;
            }
            if (Opacity < 0.99) Opacity = 1.0;
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _didDrag = false;
                _dragStartScreen = Cursor.Position;
                _dragStartLoc = Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point cur = Cursor.Position;
                int dx = cur.X - _dragStartScreen.X;
                int dy = cur.Y - _dragStartScreen.Y;
                if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4) _didDrag = true;
                if (_didDrag) Location = new Point(_dragStartLoc.X + dx, _dragStartLoc.Y + dy);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                if (_didDrag)
                {
                    ClampToScreen();
                    Action<Point> ph = PositionChangedByUser;
                    if (ph != null) ph(Location);
                }
                else
                {
                    Action ch = Clicked;
                    if (ch != null) ch();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // AntiAliasGridFit avoids ClearType color-fringing on TransparencyKey windows!
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float s = _dpiScale;
            RectangleF rc = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            Color bg = _hover ? Color.FromArgb(30, 30, 34) : Color.FromArgb(14, 14, 16);
            Color border = _hover ? Color.FromArgb(62, 62, 70) : Color.FromArgb(36, 36, 42);

            using (GraphicsPath path = NothingTheme.RoundedRectF(rc, rc.Height / 2f))
            using (SolidBrush fill = new SolidBrush(bg))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            // Status dot color: Red = ANC, Blue = Transparency, Gray = Off/Disconnected
            Color dotCol = Color.FromArgb(72, 72, 82);
            bool glow = false;
            if (_connected)
            {
                if (_anc == AncMode.High || _anc == AncMode.Mid || _anc == AncMode.Low || _anc == AncMode.Adaptive)
                {
                    dotCol = NothingTheme.AccentRed; // Красная лампочка — шумоподавление
                    glow = true;
                }
                else if (_anc == AncMode.Transparency)
                {
                    dotCol = Color.FromArgb(56, 152, 255); // Синяя лампочка — прозрачность
                    glow = true;
                }
                else
                {
                    dotCol = Color.FromArgb(115, 115, 126); // Серая — выкл
                }
            }

            string pctText = (_connected && _battery >= 0)
                ? (_battery + "%")
                : (_connected ? "..." : "--");

            // Use pixel-sized font so it is 100% crisp and centered at any Windows DPI
            float fontPx = 12.5f * s;
            float dotD = 6.5f * s;
            float gap = 6f * s;

            using (Font fPct = new Font("Consolas", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                StringFormat sf = StringFormat.GenericTypographic;
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                SizeF textSz = g.MeasureString(pctText, fPct, 200, sf);

                float totalW = dotD + gap + textSz.Width;
                float startX = (Width - totalW) / 2f;
                float dotX = startX;
                float dotY = (Height - dotD) / 2f;

                if (glow)
                {
                    float haloD = dotD + 5f * s;
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(58, dotCol)))
                        g.FillEllipse(hb, dotX - 2.5f * s, dotY - 2.5f * s, haloD, haloD);
                }

                using (SolidBrush db = new SolidBrush(dotCol))
                    g.FillEllipse(db, dotX, dotY, dotD, dotD);

                Color textCol = !_connected
                    ? NothingTheme.TextMuted
                    : (_charging ? NothingTheme.AccentAmber : (_battery <= 15 && _battery >= 0 ? NothingTheme.AccentRed : Color.White));

                float textX = dotX + dotD + gap;
                float textY = (Height - textSz.Height) / 2f;
                using (SolidBrush tb = new SolidBrush(textCol))
                    g.DrawString(pctText, fPct, tb, textX, textY, sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _zOrderTimer != null)
            {
                _zOrderTimer.Stop();
                _zOrderTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
