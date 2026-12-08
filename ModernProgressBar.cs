using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CleanTubeTurbo
{
    public sealed class ModernProgressBar : Control
    {
        private int _value;
        private string _overlayText = "0%";
        private Color _fillColor = Color.FromArgb(0, 184, 92);
        private Color _trackColor = Color.FromArgb(40, 40, 40);

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (_value != clamped)
                {
                    _value = clamped;
                    _overlayText = $"{_value}%";
                    Invalidate();
                }
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string OverlayText
        {
            get => _overlayText;
            set
            {
                if (_overlayText != value)
                {
                    _overlayText = value;
                    Invalidate();
                }
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color FillColor
        {
            get => _fillColor;
            set
            {
                if (_fillColor != value)
                {
                    _fillColor = value;
                    Invalidate();
                }
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color TrackColor
        {
            get => _trackColor;
            set
            {
                if (_trackColor != value)
                {
                    _trackColor = value;
                    Invalidate();
                }
            }
        }

        public ModernProgressBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true
            );
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            ForeColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            if (rect.Width <= 2 || rect.Height <= 2) return;

            using var trackBrush = new SolidBrush(_trackColor);
            using var borderPen = new Pen(Color.FromArgb(62, 62, 62), 1f);
            FillRoundedRect(g, trackBrush, rect, 6);
            DrawRoundedRect(g, borderPen, rect, 6);

            if (_value > 0)
            {
                int fillWidth = Math.Max(8, (int)(rect.Width * (_value / 100.0)));
                var fillRect = new Rectangle(rect.X, rect.Y, Math.Min(fillWidth, rect.Width), rect.Height);
                using var fillBrush = new SolidBrush(_fillColor);
                FillRoundedRect(g, fillBrush, fillRect, 6);
            }

            TextRenderer.DrawText(
                g,
                _overlayText,
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
            );
        }

        private static void FillRoundedRect(Graphics g, Brush brush, Rectangle bounds, int radius)
        {
            using var path = GetRoundedPath(bounds, radius);
            g.FillPath(brush, path);
        }

        private static void DrawRoundedRect(Graphics g, Pen pen, Rectangle bounds, int radius)
        {
            using var path = GetRoundedPath(bounds, radius);
            g.DrawPath(pen, path);
        }

        private static GraphicsPath GetRoundedPath(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
