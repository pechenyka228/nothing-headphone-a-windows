using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using NothingHeadphoneA.Protocol;

namespace NothingHeadphoneA.UI
{
    public class EqGraphControl : Control
    {
        private EqBand[] _bands = NothingProtocol.CreateDefault8Bands();
        private int _selectedIndex = 0;
        private int _dragIndex = -1;

        private const double MinFreq = 20.0;
        private const double MaxFreq = 20000.0;
        private const double MinDb = -6.0;
        private const double MaxDb = 6.0;
        private const double SampleRate = 48000.0;

        public EqBand[] Bands
        {
            get { return _bands; }
            set
            {
                if (value != null && value.Length > 0)
                {
                    _bands = value;
                    if (_selectedIndex >= _bands.Length) _selectedIndex = 0;
                    Invalidate();
                }
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value >= 0 && value < _bands.Length && _selectedIndex != value)
                {
                    _selectedIndex = value;
                    Invalidate();
                    Action<int> h = SelectedBandChanged;
                    if (h != null) h(_selectedIndex);
                }
            }
        }

        public event Action<int> SelectedBandChanged;
        public event Action BandsEditing;
        public event Action BandsCommitted;

        public EqGraphControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = NothingTheme.BgCard;
            Cursor = Cursors.Hand;
        }

        private RectangleF PlotRect
        {
            get { return new RectangleF(28f, 14f, Math.Max(40f, Width - 42f), Math.Max(40f, Height - 34f)); }
        }

        private float FreqToX(double freq)
        {
            RectangleF r = PlotRect;
            double logMin = Math.Log10(MinFreq);
            double logMax = Math.Log10(MaxFreq);
            double norm = (Math.Log10(Math.Max(MinFreq, Math.Min(MaxFreq, freq))) - logMin) / (logMax - logMin);
            return r.Left + (float)(norm * r.Width);
        }

        private float XToFreq(float x)
        {
            RectangleF r = PlotRect;
            double norm = Math.Max(0.0, Math.Min(1.0, (x - r.Left) / r.Width));
            double logMin = Math.Log10(MinFreq);
            double logMax = Math.Log10(MaxFreq);
            return (float)Math.Pow(10.0, logMin + norm * (logMax - logMin));
        }

        private float DbToY(double db)
        {
            RectangleF r = PlotRect;
            double norm = (MaxDb - Math.Max(MinDb, Math.Min(MaxDb, db))) / (MaxDb - MinDb);
            return r.Top + (float)(norm * r.Height);
        }

        private float YToDb(float y)
        {
            RectangleF r = PlotRect;
            double norm = Math.Max(0.0, Math.Min(1.0, (y - r.Top) / r.Height));
            double db = MaxDb - norm * (MaxDb - MinDb);
            return (float)(Math.Round(db * 10.0) / 10.0);
        }

        private static double EvaluateBandDb(EqBand b, double f)
        {
            if (Math.Abs(b.Gain) < 0.001f) return 0.0;
            double A = Math.Pow(10.0, b.Gain / 40.0);
            double w0 = 2.0 * Math.PI * b.Frequency / SampleRate;
            double cosw0 = Math.Cos(w0);
            double sinw0 = Math.Sin(w0);
            double q = Math.Max(0.2, b.Q);
            double alpha = sinw0 / (2.0 * q);

            double b0 = 1.0 + alpha * A;
            double b1 = -2.0 * cosw0;
            double b2 = 1.0 - alpha * A;
            double a0 = 1.0 + alpha / A;
            double a1 = -2.0 * cosw0;
            double a2 = 1.0 - alpha / A;

            double w = 2.0 * Math.PI * f / SampleRate;
            double cos1 = Math.Cos(w);
            double cos2 = Math.Cos(2.0 * w);
            double sin1 = Math.Sin(w);
            double sin2 = Math.Sin(2.0 * w);

            double numRe = b0 + b1 * cos1 + b2 * cos2;
            double numIm = -(b1 * sin1 + b2 * sin2);
            double denRe = a0 + a1 * cos1 + a2 * cos2;
            double denIm = -(a1 * sin1 + a2 * sin2);

            double mag2 = (numRe * numRe + numIm * numIm) / Math.Max(1e-18, denRe * denRe + denIm * denIm);
            return 10.0 * Math.Log10(Math.Max(1e-12, mag2));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            int closest = -1;
            float bestDist = 24f;
            for (int i = 0; i < _bands.Length; i++)
            {
                float bx = FreqToX(_bands[i].Frequency);
                float by = DbToY(_bands[i].Gain);
                float dist = (float)Math.Sqrt((e.X - bx) * (e.X - bx) + (e.Y - by) * (e.Y - by));
                if (dist < bestDist) { bestDist = dist; closest = i; }
            }

            if (closest >= 0)
            {
                _dragIndex = closest;
                SelectedIndex = closest;
                UpdateDraggedBand(e.X, e.Y);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragIndex >= 0 && e.Button == MouseButtons.Left) UpdateDraggedBand(e.X, e.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragIndex >= 0)
            {
                _dragIndex = -1;
                Action h = BandsCommitted;
                if (h != null) h();
            }
        }

        private void UpdateDraggedBand(int x, int y)
        {
            EqBand b = _bands[_dragIndex];
            b.Gain = YToDb(y);
            float f = XToFreq(x);
            if (f < b.MinFreq) f = b.MinFreq;
            if (f > b.MaxFreq) f = b.MaxFreq;
            b.Frequency = (float)Math.Round(f);
            Invalidate();
            Action h = BandsEditing;
            if (h != null) h();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF r = PlotRect;

            // Pure black inner graph surface with Nothing dot matrix grid
            using (GraphicsPath bgP = NothingTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 16))
            using (SolidBrush bgB = new SolidBrush(Color.FromArgb(8, 8, 10)))
                g.FillPath(bgB, bgP);

            // Subtle Nothing dot-matrix background grid
            using (SolidBrush dotB = new SolidBrush(Color.FromArgb(32, 32, 38)))
            {
                for (float gx = r.Left; gx <= r.Right; gx += 16f)
                {
                    for (float gy = r.Top; gy <= r.Bottom; gy += 16f)
                        g.FillEllipse(dotB, gx - 1f, gy - 1f, 2f, 2f);
                }
            }

            // 0 dB center hairline + axis labels
            float yZero = DbToY(0);
            using (Pen zPen = new Pen(Color.FromArgb(52, 52, 60), 1f))
                g.DrawLine(zPen, r.Left, yZero, r.Right, yZero);

            using (Font gridFont = new Font("Consolas", 7.2f))
            using (SolidBrush txtB = new SolidBrush(NothingTheme.TextMuted))
            {
                g.DrawString("+6", gridFont, txtB, 4f, DbToY(6) - 5f);
                g.DrawString(" 0", gridFont, txtB, 4f, yZero - 5f);
                g.DrawString("-6", gridFont, txtB, 4f, DbToY(-6) - 5f);

                double[] freqs = new double[] { 20, 100, 500, 1000, 5000, 20000 };
                string[] fLabels = new string[] { "20", "100", "500", "1k", "5k", "20k" };
                for (int i = 0; i < freqs.Length; i++)
                {
                    float x = FreqToX(freqs[i]);
                    SizeF sz = g.MeasureString(fLabels[i], gridFont);
                    g.DrawString(fLabels[i], gridFont, txtB, x - sz.Width / 2f, r.Bottom + 4f);
                }
            }

            // Smooth summed curve
            int steps = 140;
            PointF[] curve = new PointF[steps];
            double logMin = Math.Log10(MinFreq);
            double logMax = Math.Log10(MaxFreq);
            for (int s = 0; s < steps; s++)
            {
                double t = (double)s / (steps - 1);
                double f = Math.Pow(10.0, logMin + t * (logMax - logMin));
                double sumDb = 0.0;
                for (int b = 0; b < _bands.Length; b++) sumDb += EvaluateBandDb(_bands[b], f);
                if (sumDb > MaxDb) sumDb = MaxDb;
                if (sumDb < MinDb) sumDb = MinDb;
                curve[s] = new PointF(r.Left + (float)(t * r.Width), DbToY(sumDb));
            }

            PointF[] fillPoly = new PointF[steps + 2];
            fillPoly[0] = new PointF(r.Left, yZero);
            Array.Copy(curve, 0, fillPoly, 1, steps);
            fillPoly[steps + 1] = new PointF(r.Right, yZero);
            using (SolidBrush fillB = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
                g.FillPolygon(fillB, fillPoly);

            using (Pen curvePen = new Pen(NothingTheme.AccentWhite, 2.2f))
                g.DrawLines(curvePen, curve);

            // Band points
            for (int i = 0; i < _bands.Length; i++)
            {
                float x = FreqToX(_bands[i].Frequency);
                float y = DbToY(_bands[i].Gain);
                bool sel = (i == _selectedIndex);
                float rad = sel ? 7.5f : 4.5f;

                if (sel)
                {
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(65, 215, 25, 33)))
                        g.FillEllipse(halo, x - 13f, y - 13f, 26f, 26f);
                }

                using (SolidBrush nb = new SolidBrush(sel ? NothingTheme.AccentRed : Color.FromArgb(18, 18, 22)))
                using (Pen np = new Pen(Color.White, sel ? 2f : 1.5f))
                {
                    g.FillEllipse(nb, x - rad, y - rad, rad * 2f, rad * 2f);
                    g.DrawEllipse(np, x - rad, y - rad, rad * 2f, rad * 2f);
                }
            }
        }
    }
}
