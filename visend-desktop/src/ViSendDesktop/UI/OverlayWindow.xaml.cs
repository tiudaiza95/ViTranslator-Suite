using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using ViSendDesktop.Models;
using ViSendDesktop.Native;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace ViSendDesktop.UI;

public sealed class OverlayWindow : IDisposable
{
    private sealed class NativeOverlayForm : WinForms.Form
    {
        private List<OverlayBubbleItem> _items = new();
        private double _dpiScale = 1.0;

        public bool ExcludeFromCaptureSupported { get; private set; }

        public NativeOverlayForm()
        {
            FormBorderStyle = WinForms.FormBorderStyle.None;
            StartPosition = WinForms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Drawing.Color.FromArgb(15, 23, 34);
            SetStyle(
                WinForms.ControlStyles.AllPaintingInWmPaint |
                WinForms.ControlStyles.UserPaint |
                WinForms.ControlStyles.OptimizedDoubleBuffer |
                WinForms.ControlStyles.Opaque,
                true);
        }

        protected override bool ShowWithoutActivation => true;

        protected override WinForms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |=
                    Win32Interop.WS_EX_LAYERED |
                    Win32Interop.WS_EX_TRANSPARENT |
                    Win32Interop.WS_EX_NOACTIVATE |
                    Win32Interop.WS_EX_TOOLWINDOW |
                    Win32Interop.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32Interop.SetLayeredWindowAttributes(Handle, 0, 248, Win32Interop.LWA_ALPHA);
            try
            {
                ExcludeFromCaptureSupported = Win32Interop.SetWindowDisplayAffinity(
                    Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);
            }
            catch
            {
                ExcludeFromCaptureSupported = false;
            }
        }

        public void RenderItems(Win32Interop.RECT cropScreenRect, List<OverlayBubbleItem> items, double dpiScale)
        {
            _dpiScale = dpiScale > 0.5 ? dpiScale : 1.0;
            _items = new List<OverlayBubbleItem>(items);

            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            // Position in exact physical pixels so there is zero DPI rounding drift.
            Win32Interop.SetWindowPos(
                Handle,
                Win32Interop.HWND_TOPMOST,
                cropScreenRect.Left,
                cropScreenRect.Top,
                cropScreenRect.Width,
                cropScreenRect.Height,
                Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);

            ApplyBubbleRegion();
            if (!Visible)
            {
                Visible = true;
            }
            Invalidate();
            Update();
        }

        public void MoveTo(Win32Interop.RECT cropScreenRect)
        {
            if (!IsHandleCreated || !Visible) return;
            Win32Interop.SetWindowPos(
                Handle,
                Win32Interop.HWND_TOPMOST,
                cropScreenRect.Left,
                cropScreenRect.Top,
                0,
                0,
                Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_NOSIZE);
        }

        public void ClearItemsAndHide()
        {
            _items = new List<OverlayBubbleItem>();
            if (Visible)
            {
                Hide();
            }
        }

        private void ApplyBubbleRegion()
        {
            IntPtr unionRgn = IntPtr.Zero;
            foreach (var item in _items)
            {
                if (string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;

                int x = item.PxX;
                int y = item.PxY;
                int w = Math.Max(42, item.PxWidth);
                int h = Math.Max(20, item.PxHeight);
                int corner = (int)Math.Round((item.IsButton ? 7.0 : 10.0) * _dpiScale);
                int diam = Math.Max(2, corner * 2);

                IntPtr rgn = Win32Interop.CreateRoundRectRgn(x, y, x + w + 1, y + h + 1, diam, diam);
                if (rgn == IntPtr.Zero) continue;

                if (unionRgn == IntPtr.Zero)
                {
                    unionRgn = rgn;
                }
                else
                {
                    Win32Interop.CombineRgn(unionRgn, unionRgn, rgn, Win32Interop.RGN_OR);
                    Win32Interop.DeleteObject(rgn);
                }
            }

            if (unionRgn != IntPtr.Zero)
            {
                int res = Win32Interop.SetWindowRgn(Handle, unionRgn, true);
                if (res == 0)
                {
                    Win32Interop.DeleteObject(unionRgn);
                }
            }
            else
            {
                IntPtr empty = Win32Interop.CreateRoundRectRgn(0, 0, 0, 0, 0, 0);
                if (empty != IntPtr.Zero && Win32Interop.SetWindowRgn(Handle, empty, true) == 0)
                {
                    Win32Interop.DeleteObject(empty);
                }
            }
        }

        protected override void OnPaint(WinForms.PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            double scale = _dpiScale > 0.5 ? _dpiScale : 1.0;

            foreach (var item in _items)
            {
                if (string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;

                int bx = item.PxX;
                int by = item.PxY;
                int bw = Math.Max(42, item.PxWidth);
                int bh = Math.Max(20, item.PxHeight);
                float radius = (float)((item.IsButton ? 7.0 : 10.0) * scale);

                var fillColor = Drawing.Color.FromArgb(255, item.FillR, item.FillG, item.FillB);
                var borderColor = item.UseLightText
                    ? Drawing.Color.FromArgb(205, 0x2E, 0x43, 0x58)
                    : Drawing.Color.FromArgb(205, 0xCB, 0xD5, 0xE1);
                var fgColor = item.UseLightText
                    ? Drawing.Color.FromArgb(0xF1, 0xF5, 0xF9)
                    : Drawing.Color.FromArgb(0x0F, 0x17, 0x2A);

                var rect = new Drawing.RectangleF(bx, by, Math.Max(1, bw - 1), Math.Max(1, bh - 1));
                using (var path = CreateRoundedRectPath(rect, radius))
                using (var fillBrush = new Drawing.SolidBrush(fillColor))
                using (var borderPen = new Drawing.Pen(borderColor, 1f))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                int padH = (int)Math.Round((item.IsButton ? 6.0 : 8.0) * scale);
                int padV = (int)Math.Round((item.IsButton ? 3.0 : 4.0) * scale);
                double availDipW = Math.Max(10, (bw - padH * 2) / scale);
                double availDipH = Math.Max(10, (bh - padV * 2) / scale);
                float fontPx = (float)(ComputeAdaptiveFontSize(availDipW, availDipH, item.TranslatedVi.Length, item.IsButton) * scale);

                var textRect = new Drawing.Rectangle(
                    bx + padH,
                    by + padV,
                    Math.Max(8, bw - padH * 2),
                    Math.Max(8, bh - padV * 2));

                var flags =
                    WinForms.TextFormatFlags.WordBreak |
                    WinForms.TextFormatFlags.EndEllipsis |
                    WinForms.TextFormatFlags.VerticalCenter |
                    WinForms.TextFormatFlags.NoPrefix |
                    (item.IsButton ? WinForms.TextFormatFlags.HorizontalCenter : WinForms.TextFormatFlags.Left);

                var style = item.IsButton ? Drawing.FontStyle.Bold : Drawing.FontStyle.Regular;
                using (var font = new Drawing.Font("Segoe UI", fontPx, style, Drawing.GraphicsUnit.Pixel))
                {
                    WinForms.TextRenderer.DrawText(g, item.TranslatedVi, font, textRect, fgColor, flags);
                }

                if (!item.IsButton && bw >= (int)(120 * scale) && bh >= (int)(32 * scale))
                {
                    var tagColor = item.UseLightText
                        ? Drawing.Color.FromArgb(140, 0x7D, 0xD3, 0xFC)
                        : Drawing.Color.FromArgb(150, 0x02, 0x84, 0xC7);
                    float tagPx = (float)(8.5 * scale);
                    using var tagFont = new Drawing.Font("Segoe UI", tagPx, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
                    using var tagBrush = new Drawing.SolidBrush(tagColor);
                    var tagSize = g.MeasureString("VI", tagFont);
                    g.DrawString("VI", tagFont, tagBrush,
                        bx + bw - tagSize.Width - (float)(3 * scale),
                        by + bh - tagSize.Height - (float)(1.5 * scale));
                }
            }
        }

        private static GraphicsPath CreateRoundedRectPath(Drawing.RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
            float d = r * 2f;
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private readonly NativeOverlayForm _form;

    public bool IsVisible => _form.Visible;
    public bool ExcludeFromCaptureSupported => _form.ExcludeFromCaptureSupported;

    public OverlayWindow()
    {
        _form = new NativeOverlayForm();
    }

    public void RenderOverlay(Win32Interop.RECT cropScreenRect, List<OverlayBubbleItem> items, double dpiScale)
    {
        if (items == null || items.Count == 0 || cropScreenRect.Width <= 0 || cropScreenRect.Height <= 0)
        {
            ClearAndHide();
            return;
        }
        _form.RenderItems(cropScreenRect, items, dpiScale);
    }

    public void UpdateWindowPosition(Win32Interop.RECT cropScreenRect, double dpiScale)
    {
        _form.MoveTo(cropScreenRect);
    }

    public void ClearAndHide() => _form.ClearItemsAndHide();

    public void Hide() => _form.Hide();

    public void Close()
    {
        if (!_form.IsDisposed)
        {
            _form.Close();
            _form.Dispose();
        }
    }

    public void Dispose() => Close();

    private static double ComputeAdaptiveFontSize(double availW, double availH, int charCount, bool isButton)
    {
        if (charCount <= 0 || availW <= 10 || availH <= 10) return 12.0;
        if (isButton) return Math.Clamp(availH * 0.48, 10.5, 12.5);

        double areaPerChar = (availW * availH) / charCount;
        double scaled = Math.Sqrt(areaPerChar / 0.52);
        return Math.Clamp(scaled, 10.0, 12.8);
    }
}
