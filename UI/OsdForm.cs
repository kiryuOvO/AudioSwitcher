using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AudioSwitcher
{
    /// <summary>
    /// Frameless per-pixel alpha OSD card rendered via UpdateLayeredWindow so text and rounded corners stay crisp at any DPI.
    /// </summary>
    internal sealed class OsdForm : Form
    {
        private enum FadePhase
        {
            Hidden,
            FadingIn,
            Holding,
            FadingOut
        }

        private Bitmap _cardBitmap;
        private FadePhase _phase = FadePhase.Hidden;
        private double _opacity;
        private int _holdTicks;
        private readonly System.Windows.Forms.Timer _animTimer;

        private const int AnimIntervalMs = 16;
        private const int HoldMaxTicks = 75; // ~1.2s at 60fps

        public OsdForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;

            _animTimer = new System.Windows.Forms.Timer { Interval = AnimIntervalMs };
            _animTimer.Tick += OnAnimTick;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED | WS_EX_NOACTIVATE
                cp.ExStyle |= 0x20 | 0x80 | 0x08 | 0x00080000 | 0x08000000;
                return cp;
            }
        }

        public void ShowNotification(ToggleResult result)
        {
            float scale = GetScaleFactor();
            if (_cardBitmap != null)
            {
                _cardBitmap.Dispose();
                _cardBitmap = null;
            }
            _cardBitmap = RenderCardBitmap(result, scale);

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int margin = ScalePx(24, scale);
            Size = _cardBitmap.Size;
            Location = new Point(workArea.Right - Width - margin, workArea.Bottom - Height - margin);

            if (!Visible)
            {
                _opacity = 0.0;
                NativeMethods.ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
            }

            _phase = FadePhase.FadingIn;
            _holdTicks = 0;
            ApplyLayeredBitmap(_opacity);
            _animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            switch (_phase)
            {
                case FadePhase.FadingIn:
                    _opacity = Math.Min(1.0, _opacity + 0.16);
                    ApplyLayeredBitmap(_opacity);
                    if (_opacity >= 1.0)
                    {
                        _phase = FadePhase.Holding;
                    }
                    break;

                case FadePhase.Holding:
                    _holdTicks++;
                    if (_holdTicks >= HoldMaxTicks)
                    {
                        _phase = FadePhase.FadingOut;
                    }
                    break;

                case FadePhase.FadingOut:
                    _opacity = Math.Max(0.0, _opacity - 0.09);
                    if (_opacity <= 0.0)
                    {
                        _animTimer.Stop();
                        _phase = FadePhase.Hidden;
                        Hide();
                    }
                    else
                    {
                        ApplyLayeredBitmap(_opacity);
                    }
                    break;
            }
        }

        private void ApplyLayeredBitmap(double opacity)
        {
            if (_cardBitmap == null || !IsHandleCreated)
            {
                return;
            }

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                hBitmap = _cardBitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

                var size = new NativeMethods.SIZE { cx = _cardBitmap.Width, cy = _cardBitmap.Height };
                var ptSrc = new NativeMethods.POINT { x = 0, y = 0 };
                var ptDst = new NativeMethods.POINT { x = Left, y = Top };
                var blend = new NativeMethods.BLENDFUNCTION
                {
                    BlendOp = 0, // AC_SRC_OVER
                    BlendFlags = 0,
                    SourceConstantAlpha = (byte)Math.Round(opacity * 255),
                    AlphaFormat = 1 // AC_SRC_ALPHA
                };

                NativeMethods.UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, 2);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
                NativeMethods.DeleteDC(memDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static Bitmap RenderCardBitmap(ToggleResult result, float scale)
        {
            Color accentColor;
            Color badgeFill;
            switch (result.Kind)
            {
                case DeviceKind.Monitor:
                    accentColor = Color.FromArgb(74, 222, 128);   // Emerald green
                    badgeFill = Color.FromArgb(46, 74, 222, 128);
                    break;
                case DeviceKind.Headset:
                    accentColor = Color.FromArgb(56, 189, 248);   // Sky cyan
                    badgeFill = Color.FromArgb(46, 56, 189, 248);
                    break;
                case DeviceKind.Speaker:
                    accentColor = Color.FromArgb(167, 139, 250);  // Soft violet
                    badgeFill = Color.FromArgb(46, 167, 139, 250);
                    break;
                default:
                    accentColor = Color.FromArgb(248, 113, 113);  // Soft coral
                    badgeFill = Color.FromArgb(52, 248, 113, 113);
                    break;
            }

            int padX = ScalePx(16, scale);
            int padY = ScalePx(14, scale);
            int badgeSize = ScalePx(40, scale);
            int gap = ScalePx(14, scale);
            int shadowPad = ScalePx(8, scale);
            int radius = ScalePx(14, scale);

            using (var subFont = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular))
            using (var titleFont = new Font("Microsoft YaHei UI", 11.0f, FontStyle.Bold))
            using (var measureBmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(measureBmp))
            {
                mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                SizeF subSize = mg.MeasureString(result.Subtitle, subFont, 600, StringFormat.GenericTypographic);
                SizeF titleSize = mg.MeasureString(result.Title, titleFont, 600, StringFormat.GenericTypographic);

                int textWidth = (int)Math.Ceiling(Math.Max(subSize.Width, titleSize.Width));
                int textHeight = (int)Math.Ceiling(subSize.Height + ScalePx(3, scale) + titleSize.Height);
                int cardW = Math.Max(ScalePx(256, scale), padX * 2 + badgeSize + gap + textWidth + ScalePx(6, scale));
                int cardH = Math.Max(padY * 2 + badgeSize, padY * 2 + textHeight);

                var bmp = new Bitmap(cardW + shadowPad * 2, cardH + shadowPad * 2, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    var cardRect = new RectangleF(shadowPad, shadowPad, cardW, cardH);

                    // Soft drop shadow layers
                    for (int i = 3; i >= 1; i--)
                    {
                        var shadowRect = new RectangleF(
                            cardRect.X - i * 0.8f,
                            cardRect.Y + i * 1.5f,
                            cardRect.Width + i * 1.6f,
                            cardRect.Height + i * 1.6f);
                        using (GraphicsPath sp = CreateRoundedRect(shadowRect, radius + i))
                        using (var sb = new SolidBrush(Color.FromArgb(26 - i * 6, 0, 0, 0)))
                        {
                            g.FillPath(sb, sp);
                        }
                    }

                    // Dark translucent card surface + subtle top highlight
                    using (GraphicsPath cardPath = CreateRoundedRect(cardRect, radius))
                    using (var bgBrush = new LinearGradientBrush(
                        cardRect,
                        Color.FromArgb(240, 30, 34, 44),
                        Color.FromArgb(240, 21, 24, 32),
                        LinearGradientMode.Vertical))
                    using (var borderPen = new Pen(Color.FromArgb(42, 255, 255, 255), 1f))
                    {
                        g.FillPath(bgBrush, cardPath);
                        g.DrawPath(borderPen, cardPath);
                    }

                    // Left icon badge
                    float badgeX = cardRect.X + padX;
                    float badgeY = cardRect.Y + (cardRect.Height - badgeSize) / 2f;
                    var badgeRect = new RectangleF(badgeX, badgeY, badgeSize, badgeSize);
                    using (GraphicsPath badgePath = CreateRoundedRect(badgeRect, ScalePx(11, scale)))
                    using (var badgeBrush = new SolidBrush(badgeFill))
                    using (var badgeRing = new Pen(Color.FromArgb(72, accentColor), 1f))
                    {
                        g.FillPath(badgeBrush, badgePath);
                        g.DrawPath(badgeRing, badgePath);
                    }
                    DrawDeviceIcon(g, badgeRect, result.Kind, accentColor, scale);

                    // Two-line typography
                    float textX = badgeX + badgeSize + gap;
                    float textBlockY = cardRect.Y + (cardRect.Height - textHeight) / 2f - ScalePx(1, scale);
                    using (var subBrush = new SolidBrush(Color.FromArgb(156, 168, 188)))
                    using (var titleBrush = new SolidBrush(Color.FromArgb(245, 248, 252)))
                    {
                        g.DrawString(result.Subtitle, subFont, subBrush, textX, textBlockY, StringFormat.GenericTypographic);
                        g.DrawString(result.Title, titleFont, titleBrush, textX, textBlockY + subSize.Height + ScalePx(3, scale), StringFormat.GenericTypographic);
                    }
                }
                return bmp;
            }
        }

        private static void DrawDeviceIcon(Graphics g, RectangleF bounds, DeviceKind kind, Color color, float scale)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float stroke = Math.Max(1.6f, 1.8f * scale);

            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                if (kind == DeviceKind.Headset)
                {
                    float r = bounds.Width * 0.24f;
                    g.DrawArc(pen, cx - r, cy - r - 1f * scale, r * 2, r * 2, 180, 180);
                    float cupW = 4.2f * scale;
                    float cupH = 8.2f * scale;
                    using (GraphicsPath leftCup = CreateRoundedRect(new RectangleF(cx - r - cupW * 0.45f, cy - 1f * scale, cupW, cupH), 2f * scale))
                    using (GraphicsPath rightCup = CreateRoundedRect(new RectangleF(cx + r - cupW * 0.55f, cy - 1f * scale, cupW, cupH), 2f * scale))
                    {
                        g.FillPath(brush, leftCup);
                        g.FillPath(brush, rightCup);
                    }
                }
                else if (kind == DeviceKind.Monitor)
                {
                    float w = bounds.Width * 0.50f;
                    float h = bounds.Height * 0.34f;
                    float x = cx - w / 2f;
                    float y = cy - h / 2f - 2f * scale;
                    using (GraphicsPath screen = CreateRoundedRect(new RectangleF(x, y, w, h), 2.5f * scale))
                    {
                        g.DrawPath(pen, screen);
                    }
                    g.DrawLine(pen, cx, y + h, cx, y + h + 3.2f * scale);
                    g.DrawLine(pen, cx - 4.5f * scale, y + h + 3.5f * scale, cx + 4.5f * scale, y + h + 3.5f * scale);
                }
                else if (kind == DeviceKind.Speaker)
                {
                    float bodyW = bounds.Width * 0.20f;
                    float bodyH = bounds.Height * 0.22f;
                    float bodyX = cx - bounds.Width * 0.30f;
                    float bodyY = cy - bodyH / 2f;
                    using (GraphicsPath body = CreateRoundedRect(new RectangleF(bodyX, bodyY, bodyW, bodyH), 1.8f * scale))
                    {
                        g.FillPath(brush, body);
                    }
                    g.FillPolygon(brush, new[]
                    {
                        new PointF(bodyX + bodyW, bodyY),
                        new PointF(cx + 0.02f * bounds.Width, cy - bounds.Height * 0.27f),
                        new PointF(cx + 0.02f * bounds.Width, cy + bounds.Height * 0.27f),
                        new PointF(bodyX + bodyW, bodyY + bodyH)
                    });
                    g.DrawArc(pen, cx - 0.02f * bounds.Width, cy - bounds.Height * 0.19f, bounds.Width * 0.34f, bounds.Height * 0.38f, -50, 100);
                }
                else
                {
                    float r = bounds.Width * 0.25f;
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
                    g.DrawLine(pen, cx, cy - r * 0.45f, cx, cy + r * 0.1f);
                    g.FillEllipse(brush, cx - stroke * 0.6f, cy + r * 0.35f, stroke * 1.2f, stroke * 1.2f);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private float GetScaleFactor()
        {
            using (Graphics g = CreateGraphics())
            {
                return g.DpiX / 96f;
            }
        }

        private static int ScalePx(int px, float scale)
        {
            return (int)Math.Round(px * scale);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Dispose();
                if (_cardBitmap != null)
                {
                    _cardBitmap.Dispose();
                    _cardBitmap = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
