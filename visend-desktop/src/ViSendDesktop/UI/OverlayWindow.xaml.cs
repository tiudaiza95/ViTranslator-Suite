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
    // Only the small switch islands receive mouse events. Chat selection, scrolling
    // and links elsewhere continue to go directly to the underlying application.
    public static Drawing.Rectangle SwitchBounds(OverlayBubbleItem item, int width, double scale)
    {
        int pad = Math.Max(2, (int)Math.Round(4 * scale));
        int w = Math.Min(width, (int)Math.Round(44 * scale));
        int h = Math.Max(1, Math.Min(item.PxHeight - 2, (int)Math.Round(25 * scale)));
        int left = item.PxX - pad - w, right = item.PxX + item.PxWidth + pad;
        int y = item.PxY + (item.PxHeight - h) / 2;
        if (left >= 0 && (right + w > width || item.PxX * 2 + item.PxWidth >= width))
            return new(left, y, w, h);
        if (right + w <= width) return new(right, y, w, h);
        int compact = (int)Math.Round(36 * scale);
        if (item.PxX >= compact + pad) return new(0, y, item.PxX - pad, h);
        if (width - right >= compact) return new(right, y, width - right, h);
        // On a full-width bubble use the timestamp corner and reserve a text inset.
        return new(Math.Clamp(item.PxX + item.PxWidth - w - 2, 0, width - w),
            item.PxY + item.PxHeight - h - 1, w, h);
    }

    private sealed class BubbleSwitches : WinForms.Form
    {
        private readonly NativeOverlayForm _owner;
        private readonly List<(Drawing.Rectangle Bounds, OverlayBubbleItem Item)> _buttons = new();
        public bool Excluded { get; private set; }

        public BubbleSwitches(NativeOverlayForm owner)
        {
            _owner = owner;
            FormBorderStyle = WinForms.FormBorderStyle.None;
            StartPosition = WinForms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Cursor = WinForms.Cursors.Hand;
            BackColor = Drawing.Color.FromArgb(21, 59, 78);
        }

        protected override bool ShowWithoutActivation => true;
        protected override WinForms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Win32Interop.WS_EX_NOACTIVATE | Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32Interop.SetLayeredWindowAttributes(Handle, 0, 255, Win32Interop.LWA_ALPHA);
            Excluded = Win32Interop.SetWindowDisplayAffinity(Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);
        }

        protected override void WndProc(ref WinForms.Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE, MA_NOACTIVATE
            base.WndProc(ref m);
        }

        public void Display(Win32Interop.RECT rect, List<OverlayBubbleItem> items)
        {
            _buttons.Clear();
            var shape = new Drawing.Region();
            shape.MakeEmpty();
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;
                var box = SwitchBounds(item, rect.Width, _owner.ScaleFactor);
                _buttons.Add((box, item));
                using var path = CreateRoundedRectPath(box, box.Height / 2f);
                shape.Union(path);
            }
            Region = shape;
            Reposition(rect);
            if (!Visible) Show();
            Invalidate();
            Update();
        }

        public void Reposition(Win32Interop.RECT rect) =>
            Win32Interop.SetWindowPos(Handle, Win32Interop.HWND_TOPMOST, rect.Left, rect.Top,
                rect.Width, rect.Height, Win32Interop.SWP_NOACTIVATE);

        protected override void OnMouseClick(WinForms.MouseEventArgs e)
        {
            if (e.Button != WinForms.MouseButtons.Left) return;
            foreach (var (box, item) in _buttons)
            {
                if (!box.Contains(e.Location)) continue;
                _owner.Toggle(item);
                Invalidate(box);
                break;
            }
        }

        protected override void OnPaint(WinForms.PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var font = new Drawing.Font("Segoe UI", (float)(11.5 * _owner.ScaleFactor),
                Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var highlight = new Drawing.SolidBrush(Drawing.Color.FromArgb(109, 215, 247));
            using var outline = new Drawing.Pen(highlight, 1.5f);
            foreach (var (box, item) in _buttons)
            {
                if (!box.IntersectsWith(e.ClipRectangle)) continue;
                bool original = _owner.IsOriginal(item);
                using var path = CreateRoundedRectPath(new Drawing.RectangleF(box.X + 1, box.Y + 1,
                    box.Width - 2, box.Height - 2), box.Height / 2f);
                if (original) g.FillPath(highlight, path);
                g.DrawPath(outline, path);
                WinForms.TextRenderer.DrawText(g, original ? "Dịch" : "Gốc", font, box,
                    original ? BackColor : Drawing.Color.White,
                    WinForms.TextFormatFlags.HorizontalCenter | WinForms.TextFormatFlags.VerticalCenter |
                    WinForms.TextFormatFlags.NoPadding | WinForms.TextFormatFlags.SingleLine);
            }
        }
    }

    private sealed class NativeOverlayForm : WinForms.Form
    {
        private List<OverlayBubbleItem> _items = new();
        private double _dpiScale = 1.0;

        private readonly BubbleSwitches _switches;
        private static (int X, int Y, string Text) Identity(OverlayBubbleItem item) =>
            (item.PxX, item.PxY, item.OriginalText);
        private readonly HashSet<(int X, int Y, string Text)> _originals = new();
        private bool _excluded;
        public double ScaleFactor => _dpiScale;
        public bool ExcludeFromCaptureSupported => _excluded && _switches.Excluded;
        public bool IsOriginal(OverlayBubbleItem item) => _originals.Contains(Identity(item));
        public event Action? Toggled;

        public void Toggle(OverlayBubbleItem item)
        {
            if (!_originals.Add(Identity(item))) _originals.Remove(Identity(item));
            ApplyBubbleRegion();
            Invalidate();
            Update();
            Toggled?.Invoke();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _switches.Dispose();
            base.Dispose(disposing);
        }

        public NativeOverlayForm()
        {
            _switches = new BubbleSwitches(this);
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
                _excluded = Win32Interop.SetWindowDisplayAffinity(
                    Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);
            }
            catch
            {
                _excluded = false;
            }
        }

        public void RenderItems(Win32Interop.RECT cropScreenRect, List<OverlayBubbleItem> items, double dpiScale)
        {
            _dpiScale = dpiScale > 0.5 ? dpiScale : 1.0;
            _items = new List<OverlayBubbleItem>(items);
            _originals.IntersectWith(_items.Select(Identity));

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
                Win32Interop.SWP_NOACTIVATE);

            ApplyBubbleRegion();
            if (!Visible)
            {
                Visible = true;
            }
            Invalidate();
            Update();
            _switches.Display(cropScreenRect, _items);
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
            _switches.Reposition(cropScreenRect);
        }

        public void ClearItemsAndHide()
        {
            _items.Clear();
            _originals.Clear();
            HideLayers();
        }

        public void HideLayers()
        {
            _switches.Hide();
            Hide();
        }

        private void ApplyBubbleRegion()
        {
            IntPtr unionRgn = IntPtr.Zero;
            foreach (var item in _items)
            {
                if (IsOriginal(item) || string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;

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
            e.Graphics.Clear(BackColor);
            DrawBubbles(e.Graphics);
        }

        public void DrawBubbles(Drawing.Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            double scale = _dpiScale > 0.5 ? _dpiScale : 1.0;

            foreach (var item in _items)
            {
                if (IsOriginal(item) || string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;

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
                var button = SwitchBounds(item, ClientSize.Width, scale);
                int inset = button.Left >= bx && button.Left < bx + bw ? button.Width : 0;
                double availDipW = Math.Max(10, (bw - padH * 2 - inset) / scale);
                double availDipH = Math.Max(10, (bh - padV * 2) / scale);
                float fontPx = (float)(ComputeAdaptiveFontSize(availDipW, availDipH, item.TranslatedVi.Length, item.IsButton) * scale);

                var textRect = new Drawing.Rectangle(
                    bx + padH,
                    by + padV,
                    Math.Max(8, bw - padH * 2 - inset),
                    Math.Max(8, bh - padV * 2));

                var flags =
                    WinForms.TextFormatFlags.NoPadding |
                    WinForms.TextFormatFlags.WordBreak |
                    WinForms.TextFormatFlags.EndEllipsis |
                    WinForms.TextFormatFlags.VerticalCenter |
                    WinForms.TextFormatFlags.NoPrefix |
                    (item.IsButton ? WinForms.TextFormatFlags.HorizontalCenter : WinForms.TextFormatFlags.Left);

                var style = item.IsButton ? Drawing.FontStyle.Bold : Drawing.FontStyle.Regular;
                float minSize = (float)(10 * scale);
                for (;; fontPx = Math.Max(minSize, fontPx - 0.8f))
                {
                    using var font = new Drawing.Font("Segoe UI", fontPx, style, Drawing.GraphicsUnit.Pixel);
                    if (fontPx > minSize)
                    {
                        var needed = WinForms.TextRenderer.MeasureText(g, item.TranslatedVi, font,
                            new Drawing.Size(textRect.Width, int.MaxValue),
                            WinForms.TextFormatFlags.NoPadding | WinForms.TextFormatFlags.WordBreak |
                            WinForms.TextFormatFlags.NoPrefix);
                        if (needed.Height > textRect.Height || needed.Width > textRect.Width) continue;
                    }
                    WinForms.TextRenderer.DrawText(g, item.TranslatedVi, font, textRect, fgColor, flags);
                    break;
                }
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

    public void Hide() => _form.HideLayers();

    public event Action Toggled
    {
        add => _form.Toggled += value;
        remove => _form.Toggled -= value;
    }

    public Drawing.Bitmap CaptureVisibleChat(Win32Interop.RECT crop)
    {
        var image = new Drawing.Bitmap(crop.Width, crop.Height, Drawing.Imaging.PixelFormat.Format24bppRgb);
        try
        {
            using var g = Drawing.Graphics.FromImage(image);
            g.CopyFromScreen(crop.Left, crop.Top, 0, 0, image.Size, Drawing.CopyPixelOperation.SourceCopy);
            _form.DrawBubbles(g);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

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
