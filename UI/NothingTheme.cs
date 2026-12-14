using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NothingHeadphoneA.UI
{
    public static class NothingTheme
    {
        // Authentic Nothing OS monochrome + signature red palette
        public static readonly Color BgWindow = Color.FromArgb(0, 0, 0);
        public static readonly Color BgCard = Color.FromArgb(20, 20, 22);
        public static readonly Color BgCardElevated = Color.FromArgb(28, 28, 32);
        public static readonly Color BgPill = Color.FromArgb(30, 30, 34);
        public static readonly Color BgPillHover = Color.FromArgb(42, 42, 48);
        public static readonly Color BorderSubtle = Color.FromArgb(38, 38, 44);
        public static readonly Color TextPrimary = Color.FromArgb(245, 245, 247);
        public static readonly Color TextSecondary = Color.FromArgb(142, 142, 152);
        public static readonly Color TextMuted = Color.FromArgb(92, 92, 102);
        public static readonly Color AccentRed = Color.FromArgb(215, 25, 33);
        public static readonly Color AccentRedHover = Color.FromArgb(236, 40, 48);
        public static readonly Color AccentBlue = Color.FromArgb(56, 152, 255);
        public static readonly Color AccentWhite = Color.FromArgb(245, 245, 247);
        public static readonly Color AccentGreen = Color.FromArgb(74, 222, 128);
        public static readonly Color AccentAmber = Color.FromArgb(251, 191, 36);

        public static readonly Font FontBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontBodyBold = new Font("Segoe UI Semibold", 9.5f, FontStyle.Regular);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.2f, FontStyle.Regular);
        public static readonly Font FontSection = new Font("Consolas", 8f, FontStyle.Bold);
        public static readonly Font FontMono = new Font("Consolas", 9.5f, FontStyle.Bold);
        public static readonly Font FontMonoBig = new Font("Consolas", 26f, FontStyle.Bold);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            if (d <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            Rectangle arc = new Rectangle(bounds.Location, new Size(d, d));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath RoundedRectF(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            if (d <= 0.1f) { path.AddRectangle(bounds); return path; }
            RectangleF arc = new RectangleF(bounds.Location, new SizeF(d, d));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color BatteryColor(int level, bool connected)
        {
            if (!connected || level < 0) return TextMuted;
            if (level <= 15) return AccentRed;
            if (level <= 30) return AccentAmber;
            return AccentWhite;
        }

        public static Icon CreateBatteryIcon(int level, bool charging, bool connected)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                using (GraphicsPath bgPath = RoundedRect(new Rectangle(1, 1, 30, 30), 8))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(14, 14, 16)))
                using (Pen border = new Pen(connected ? Color.FromArgb(72, 72, 80) : Color.FromArgb(44, 44, 50), 1.3f))
                {
                    g.FillPath(bg, bgPath);
                    g.DrawPath(border, bgPath);
                }

                string txt = (connected && level >= 0) ? level.ToString() : "--";
                float fontSize = txt.Length >= 3 ? 9.5f : 12.5f;
                Color fg = connected && level >= 0 ? Color.White : Color.FromArgb(120, 120, 130);
                using (Font f = new Font("Consolas", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush b = new SolidBrush(fg))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(txt, f, b, new RectangleF(0, 1, 32, 23), sf);
                }

                int barW = 20;
                int fillW = (connected && level >= 0) ? (int)Math.Round(barW * (level / 100.0)) : 0;
                using (SolidBrush track = new SolidBrush(Color.FromArgb(48, 48, 56)))
                    g.FillRectangle(track, 6, 25, barW, 2);
                if (fillW > 0)
                {
                    Color barCol = charging ? AccentAmber : (level <= 15 ? AccentRed : AccentWhite);
                    using (SolidBrush fill = new SolidBrush(barCol))
                        g.FillRectangle(fill, 6, 25, fillW, 2);
                }

                IntPtr hIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                finally { DestroyIcon(hIcon); }
            }
        }
    }

    // Authentic Nothing OS 5x7 dot-matrix text renderer (zero font dependencies)
    public static class DotMatrixFont
    {
        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            {'A', new[]{"01110","10001","10001","11111","10001","10001","10001"}},
            {'B', new[]{"11110","10001","10001","11110","10001","10001","11110"}},
            {'C', new[]{"01110","10001","10000","10000","10000","10001","01110"}},
            {'D', new[]{"11110","10001","10001","10001","10001","10001","11110"}},
            {'E', new[]{"11111","10000","10000","11110","10000","10000","11111"}},
            {'F', new[]{"11111","10000","10000","11110","10000","10000","10000"}},
            {'G', new[]{"01110","10001","10000","10111","10001","10001","01110"}},
            {'H', new[]{"10001","10001","10001","11111","10001","10001","10001"}},
            {'I', new[]{"01110","00100","00100","00100","00100","00100","01110"}},
            {'K', new[]{"10001","10010","10100","11000","10100","10010","10001"}},
            {'L', new[]{"10000","10000","10000","10000","10000","10000","11111"}},
            {'M', new[]{"10001","11011","10101","10101","10001","10001","10001"}},
            {'N', new[]{"10001","11001","10101","10011","10001","10001","10001"}},
            {'O', new[]{"01110","10001","10001","10001","10001","10001","01110"}},
            {'P', new[]{"11110","10001","10001","11110","10000","10000","10000"}},
            {'Q', new[]{"01110","10001","10001","10001","10101","10010","01101"}},
            {'R', new[]{"11110","10001","10001","11110","10100","10010","10001"}},
            {'S', new[]{"01111","10000","10000","01110","00001","00001","11110"}},
            {'T', new[]{"11111","00100","00100","00100","00100","00100","00100"}},
            {'U', new[]{"10001","10001","10001","10001","10001","10001","01110"}},
            {'V', new[]{"10001","10001","10001","10001","10001","01010","00100"}},
            {'W', new[]{"10001","10001","10001","10101","10101","11011","10001"}},
            {'X', new[]{"10001","10001","01010","00100","01010","10001","10001"}},
            {'Y', new[]{"10001","10001","01010","00100","00100","00100","00100"}},
            {'a', new[]{"00000","00000","01110","00001","01111","10001","01111"}},
            {'(', new[]{"00100","01000","10000","10000","10000","01000","00100"}},
            {')', new[]{"00100","00010","00001","00001","00001","00010","00100"}},
            {'0', new[]{"01110","10001","10011","10101","11001","10001","01110"}},
            {'1', new[]{"00100","01100","00100","00100","00100","00100","01110"}},
            {'2', new[]{"01110","10001","00001","00110","01000","10000","11111"}},
            {'3', new[]{"11110","00001","00001","01110","00001","00001","11110"}},
            {'4', new[]{"00010","00110","01010","10010","11111","00010","00010"}},
            {'5', new[]{"11111","10000","11110","00001","00001","10001","01110"}},
            {'6', new[]{"01110","10000","11110","10001","10001","10001","01110"}},
            {'7', new[]{"11111","00001","00010","00100","01000","01000","01000"}},
            {'8', new[]{"01110","10001","10001","01110","10001","10001","01110"}},
            {'9', new[]{"01110","10001","10001","01111","00001","00001","01110"}},
            {'%', new[]{"11001","11010","00100","00100","01011","10011","00000"}},
            {'-', new[]{"00000","00000","00000","11111","00000","00000","00000"}},
            {'.', new[]{"00000","00000","00000","00000","00000","01100","01100"}},
            {' ', new[]{"000","000","000","000","000","000","000"}}
        };

        public static void Draw(Graphics g, string text, float x, float y, float dotSize, float pitch, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush br = new SolidBrush(color))
            {
                float cx = x;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    string[] rows;
                    if (!Glyphs.TryGetValue(c, out rows))
                    {
                        if (!Glyphs.TryGetValue(char.ToUpperInvariant(c), out rows))
                            rows = Glyphs[' '];
                    }
                    int cols = rows[0].Length;
                    for (int r = 0; r < rows.Length; r++)
                    {
                        for (int col = 0; col < cols; col++)
                        {
                            if (rows[r][col] == '1')
                            {
                                g.FillEllipse(br, cx + col * pitch, y + r * pitch, dotSize, dotSize);
                            }
                        }
                    }
                    cx += (cols + 1.3f) * pitch;
                }
            }
        }
    }

    public class PillButton : Control
    {
        private bool _hover;
        private bool _active;
        private bool _redAccent;
        private int _radius = 16;

        public bool Active
        {
            get { return _active; }
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        public bool RedAccent
        {
            get { return _redAccent; }
            set { if (_redAccent != value) { _redAccent = value; Invalidate(); } }
        }

        public int CornerRadius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = NothingTheme.FontBodyBold;
            Cursor = Cursors.Hand;
            Size = new Size(100, 34);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color bg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : NothingTheme.BgCard;
            using (SolidBrush b = new SolidBrush(bg))
                e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color hostBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : NothingTheme.BgCard;
            g.Clear(hostBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rc = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color bg, fg;

            if (!Enabled)
            {
                bg = Color.FromArgb(24, 24, 28);
                fg = NothingTheme.TextMuted;
            }
            else if (_active)
            {
                bg = _redAccent
                    ? (_hover ? NothingTheme.AccentRedHover : NothingTheme.AccentRed)
                    : Color.FromArgb(242, 242, 245);
                fg = _redAccent ? Color.White : Color.FromArgb(10, 10, 12);
            }
            else
            {
                bg = _hover ? NothingTheme.BgPillHover : NothingTheme.BgPill;
                fg = NothingTheme.TextPrimary;
            }

            float r = Math.Min((float)_radius, rc.Height / 2f);
            using (GraphicsPath path = NothingTheme.RoundedRectF(rc, r))
            using (SolidBrush br = new SolidBrush(bg))
            {
                g.FillPath(br, path);
            }

            using (SolidBrush tb = new SolidBrush(fg))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, tb, rc, sf);
            }
        }
    }

    // Large Nothing X-style icon card for ANC / Transparency / Off
    public class NothingModeTile : Control
    {
        public int IconKind; // 0 = ANC, 1 = Transparency, 2 = Off
        private bool _active;
        private bool _hover;

        public bool Active
        {
            get { return _active; }
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        public NothingModeTile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = NothingTheme.FontSmall;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color hostBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : NothingTheme.BgCard;
            g.Clear(hostBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle rc = new Rectangle(1, 1, Width - 3, Height - 3);
            Color bg = _active
                ? (IconKind == 0 ? NothingTheme.AccentRed : (IconKind == 1 ? NothingTheme.AccentBlue : NothingTheme.AccentWhite))
                : (_hover ? NothingTheme.BgPillHover : NothingTheme.BgPill);
            Color fg = _active
                ? (IconKind == 2 ? Color.FromArgb(12, 12, 14) : Color.White)
                : NothingTheme.TextPrimary;

            using (GraphicsPath path = NothingTheme.RoundedRect(rc, 16))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, path);

            // Minimalist vector icon centered in top half
            float cx = Width / 2f;
            float cy = 24f;
            using (Pen p = new Pen(fg, 1.8f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (IconKind == 0) // ANC: centered solid dot + 2 quiet arcs
                {
                    using (SolidBrush sb = new SolidBrush(fg))
                        g.FillEllipse(sb, cx - 4f, cy - 4f, 8f, 8f);
                    g.DrawArc(p, cx - 10f, cy - 10f, 20f, 20f, 145, 70);
                    g.DrawArc(p, cx - 10f, cy - 10f, 20f, 20f, -35, 70);
                }
                else if (IconKind == 1) // Transparency: open ring + outward waves
                {
                    g.DrawEllipse(p, cx - 4.5f, cy - 4.5f, 9f, 9f);
                    g.DrawArc(p, cx - 10f, cy - 10f, 20f, 20f, -45, 90);
                    g.DrawArc(p, cx - 14f, cy - 14f, 28f, 28f, -38, 76);
                }
                else // Off: minimalist slashed circle
                {
                    g.DrawEllipse(p, cx - 8f, cy - 8f, 16f, 16f);
                    g.DrawLine(p, cx - 6f, cy - 6f, cx + 6f, cy + 6f);
                }
            }

            using (SolidBrush tb = new SolidBrush(fg))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, tb, new RectangleF(4, 40, Width - 8, 22), sf);
            }
        }
    }

    // Sleek custom Nothing slider (completely replaces ugly WinForms TrackBar!)
    public class NothingSlider : Control
    {
        private int _min = -6;
        private int _max = 6;
        private int _val = 0;
        private bool _dragging;
        private bool _redFill = true;

        public int Minimum { get { return _min; } set { _min = value; if (_val < _min) _val = _min; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; if (_val > _max) _val = _max; Invalidate(); } }
        public bool RedFill { get { return _redFill; } set { _redFill = value; Invalidate(); } }

        public int Value
        {
            get { return _val; }
            set
            {
                int nv = Math.Max(_min, Math.Min(_max, value));
                if (_val != nv) { _val = nv; Invalidate(); }
            }
        }

        public event EventHandler ValueChanged;

        public NothingSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(200, 24);
            Cursor = Cursors.Hand;
        }

        private void SetFromX(int x)
        {
            int pad = 9;
            float t = (float)(x - pad) / Math.Max(1, Width - pad * 2);
            t = Math.Max(0f, Math.Min(1f, t));
            int nv = (int)Math.Round(_min + t * (_max - _min));
            if (nv != _val)
            {
                _val = nv;
                Invalidate();
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _dragging = true; SetFromX(e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && e.Button == MouseButtons.Left) SetFromX(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color hostBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : NothingTheme.BgCard;
            g.Clear(hostBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int pad = 9;
            float trackW = Math.Max(1, Width - pad * 2);
            float cy = Height / 2f;
            float norm = (_max > _min) ? (float)(_val - _min) / (_max - _min) : 0f;
            float thumbX = pad + norm * trackW;

            // Track
            using (GraphicsPath tp = NothingTheme.RoundedRectF(new RectangleF(pad, cy - 2.5f, trackW, 5f), 2.5f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(44, 44, 52)))
                g.FillPath(tb, tp);

            // Active fill (from center 0 if bipolar, or from left if unipolar)
            Color fillCol = _redFill ? NothingTheme.AccentRed : NothingTheme.AccentWhite;
            float fillStart, fillEnd;
            if (_min < 0 && _max > 0)
            {
                float zeroNorm = (float)(0 - _min) / (_max - _min);
                float zeroX = pad + zeroNorm * trackW;
                fillStart = Math.Min(zeroX, thumbX);
                fillEnd = Math.Max(zeroX, thumbX);
            }
            else
            {
                fillStart = pad;
                fillEnd = thumbX;
            }

            if (fillEnd - fillStart > 1f)
            {
                using (GraphicsPath fp = NothingTheme.RoundedRectF(new RectangleF(fillStart, cy - 2.5f, fillEnd - fillStart, 5f), 2.5f))
                using (SolidBrush fb = new SolidBrush(fillCol))
                    g.FillPath(fb, fp);
            }

            // Crisp circular thumb
            float r = _dragging ? 8f : 7f;
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, thumbX - r, cy - r, r * 2f, r * 2f);
        }
    }

    public class NothingToggle : Control
    {
        private bool _checked;
        private bool _hover;

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        public event EventHandler Toggled;

        public NothingToggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(46, 26);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            _checked = !_checked;
            Invalidate();
            EventHandler h = Toggled;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color hostBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : NothingTheme.BgCard;
            g.Clear(hostBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Rectangle track = new Rectangle(1, 1, Width - 3, Height - 3);
            Color trackColor = !Enabled
                ? Color.FromArgb(30, 30, 34)
                : (_checked ? NothingTheme.AccentRed : (_hover ? Color.FromArgb(54, 54, 62) : Color.FromArgb(40, 40, 46)));

            using (GraphicsPath p = NothingTheme.RoundedRect(track, track.Height / 2))
            using (SolidBrush b = new SolidBrush(trackColor))
                g.FillPath(b, p);

            int knobSize = track.Height - 6;
            int kx = _checked ? (track.Right - knobSize - 3) : (track.Left + 3);
            int ky = track.Top + 3;
            using (SolidBrush kb = new SolidBrush(Enabled ? Color.White : Color.FromArgb(110, 110, 120)))
                g.FillEllipse(kb, kx, ky, knobSize, knobSize);
        }
    }

    public class RoundedCardPanel : Panel
    {
        public int CornerRadius = 20;

        public RoundedCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = NothingTheme.BgCard;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush winBg = new SolidBrush(NothingTheme.BgWindow))
                g.FillRectangle(winBg, ClientRectangle);

            RectangleF rc = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = NothingTheme.RoundedRectF(rc, CornerRadius))
            using (SolidBrush fill = new SolidBrush(NothingTheme.BgCard))
            using (Pen border = new Pen(Color.FromArgb(36, 36, 42), 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }
    }
}
