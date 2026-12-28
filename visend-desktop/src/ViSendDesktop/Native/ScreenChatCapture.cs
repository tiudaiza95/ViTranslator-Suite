using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using ViSendDesktop.Core;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace ViSendDesktop.Native;

public sealed class CapturedChatPane
{
    public Win32Interop.RECT CropScreenRect { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public ulong HeaderHash { get; set; }
    public ulong ContentHash { get; set; }
    public ulong DetailHash { get; set; }
    public string JpegBase64 { get; set; } = string.Empty;
    public string AnnotatedJpegBase64 { get; set; } = string.Empty;
    public List<DetectedBubbleBand> Bands { get; set; } = new();
    public byte CanvasR { get; set; } = 15;
    public byte CanvasG { get; set; } = 23;
    public byte CanvasB { get; set; } = 34;
}

public static class ScreenChatCapture
{
    public static ulong ComputePerceptualHash(byte[] gray16x4)
    {
        if (gray16x4 == null || gray16x4.Length < 64) return 0UL;

        ulong sum = 0;
        for (int i = 0; i < 64; i++) sum += gray16x4[i];
        double avg = sum / 64.0;

        ulong hash = 0;
        for (int i = 0; i < 64; i++)
        {
            if (gray16x4[i] >= avg)
            {
                hash |= (1UL << i);
            }
        }
        return hash;
    }

    public static int HammingDistance(ulong a, ulong b) => BitOperations.PopCount(a ^ b);

    // Telegram lets the user resize both side panels. Look for a persistent
    // vertical edge across the message area, excluding the header and composer.
    // Only the final cropped conversation is encoded for Vision.
    public static (int Left, int Right) FindChatColumns(byte[] bgr, int width, int rows, int stride)
    {
        if (width < 400 || rows < 8 || stride < width * 3 || bgr.Length < (long)rows * stride)
            return (0, width);

        int Divider(int start, int end)
        {
            int best = 0, bestScore = 0;
            for (int x = start; x < end; x++)
            {
                int hits = 0, score = 0;
                for (int y = 0; y < rows; y++)
                {
                    int i = y * stride + 3 * x;
                    int delta = Math.Abs(bgr[i] - bgr[i - 3]) + Math.Abs(bgr[i + 1] - bgr[i - 2]) +
                                Math.Abs(bgr[i + 2] - bgr[i - 1]);
                    if (delta >= 10) { hits++; score += Math.Min(65, delta); }
                }
                if (hits * 10 >= rows * 8 && score > bestScore) { best = x; bestScore = score; }
            }
            return best;
        }

        int left = Divider(Math.Max(width / 28, 45), width / 2);
        int right = Divider(width * 57 / 100, width - 60);
        if (right == 0) right = width;
        return (left, right);
    }

    public static bool ShouldKeepPreviousColumns(int prevLeft, int prevRight, int newLeft, int newRight, int tolerancePx = 6) =>
        prevLeft > 0 &&
        Math.Abs(newLeft - prevLeft) <= tolerancePx &&
        Math.Abs(newRight - prevRight) <= tolerancePx;

    private static (IntPtr Hwnd, Win32Interop.RECT Frame, long At, int Left, int Right) _columns;

    private static (int Left, int Right) GetTelegramColumns(IntPtr hwnd, Win32Interop.RECT frame, double dpi)
    {
        long now = Environment.TickCount64;
        bool sameFrame = _columns.Hwnd == hwnd && _columns.Frame.Equals(frame);
        if (sameFrame && now - _columns.At < 5000)
            return (_columns.Left, _columns.Right);
        int width = frame.Width;
        int margin = (int)(110 * dpi);
        int height = frame.Height - 2 * margin;
        if (height < 80 || width > 8192 || height > 8192) return (0, width);
        using var local = new Drawing.Bitmap(width, height, Imaging.PixelFormat.Format24bppRgb);
        using (var g = Drawing.Graphics.FromImage(local))
            g.CopyFromScreen(frame.Left, frame.Top + margin, 0, 0, local.Size, Drawing.CopyPixelOperation.SourceCopy);
        const int rows = 32;
        int stride = width * 3;
        var sample = new byte[rows * stride];
        var data = local.LockBits(new Drawing.Rectangle(0, 0, width, height), Imaging.ImageLockMode.ReadOnly,
            Imaging.PixelFormat.Format24bppRgb);
        try
        {
            for (var y = 0; y < rows; y++)
                Marshal.Copy(data.Scan0 + (y * height / rows) * data.Stride, sample, y * stride, stride);
        }
        finally { local.UnlockBits(data); }
        var edges = FindChatColumns(sample, width, rows, stride);
        if (sameFrame && ShouldKeepPreviousColumns(_columns.Left, _columns.Right, edges.Left, edges.Right))
        {
            _columns = (hwnd, frame, now, _columns.Left, _columns.Right);
            return (_columns.Left, _columns.Right);
        }
        _columns = (hwnd, frame, now, edges.Left, edges.Right);
        return edges;
    }

    public static bool TryGetChatPaneCropRect(IntPtr hwnd, out Win32Interop.RECT cropRect)
    {
        cropRect = default;
        if (!Win32Interop.TryGetWindowBounds(hwnd, out var rect)) return false;

        int w = rect.Width;
        int h = rect.Height;
        if (w < 260 || h < 200) return false;

        int leftOffset;
        int rightOffset;
        if (w >= 960)
        {
            // Wide chat app with sidebar + optional right profile panel (Telegram Desktop)
            leftOffset = (int)(w * 0.255);
            rightOffset = (int)(w * 0.745);
        }
        else if (w >= 640)
        {
            leftOffset = (int)(w * 0.265);
            rightOffset = (int)(w * 0.975);
        }
        else
        {
            leftOffset = (int)(w * 0.04);
            rightOffset = (int)(w * 0.96);
        }

        var dpi = Win32Interop.GetWindowDpiScale(hwnd);
        if (w >= 600 * dpi && hwnd == Win32Interop.GetForegroundWindow())
        {
            try
            {
                Win32Interop.GetWindowThreadProcessId(hwnd, out var pid);
                using var proc = Process.GetProcessById((int)pid);
                if (proc.ProcessName.Equals("Telegram", StringComparison.OrdinalIgnoreCase))
                {
                    var edges = GetTelegramColumns(hwnd, rect, dpi);
                    if (edges.Left > 0 && edges.Right - edges.Left >= 230 * dpi)
                    {
                        leftOffset = edges.Left + 3;
                        rightOffset = edges.Right - 5;
                    }
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or
                                        ExternalException or InvalidOperationException)
            {
                // Transient resize or process exit. Keep the conservative center crop.
            }
        }
        int top = rect.Top + (int)(32 * dpi);
        int bottom = rect.Bottom - (int)(54 * dpi);
        if (rightOffset - leftOffset < 160 || bottom - top < 140) return false;

        cropRect = new Win32Interop.RECT
        {
            Left = rect.Left + leftOffset,
            Top = top,
            Right = rect.Left + rightOffset,
            Bottom = bottom
        };
        return true;
    }

    public static bool TryCaptureHeaderHash(IntPtr hwnd, out ulong hash)
    {
        return TryCapturePaneHashes(hwnd, out hash, out _, out _);
    }

    public static bool TryCapturePaneHashes(
        IntPtr hwnd,
        out ulong headerHash,
        out ulong contentHash,
        out Win32Interop.RECT cropScreenRect) =>
        TryCapturePaneHashes(hwnd, out headerHash, out contentHash, out cropScreenRect, out _);

    public static bool TryCapturePaneHashes(
        IntPtr hwnd, out ulong headerHash, out ulong contentHash,
        out Win32Interop.RECT cropScreenRect, out ulong detailHash)
    {
        detailHash = 0;
        headerHash = 0UL;
        contentHash = 0UL;
        if (!TryGetChatPaneCropRect(hwnd, out cropScreenRect)) return false;

        int cropW = cropScreenRect.Width;
        int cropH = cropScreenRect.Height;
        try
        {
            using var paneBmp = new Drawing.Bitmap(cropW, cropH, Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(paneBmp))
            {
                g.CopyFromScreen(cropScreenRect.Left, cropScreenRect.Top, 0, 0,
                    new Drawing.Size(cropW, cropH), Drawing.CopyPixelOperation.SourceCopy);
            }

            int hdrH = Math.Min((int)(48 * Win32Interop.GetWindowDpiScale(hwnd)), cropH / 4);
            headerHash = ComputeRegionHash(paneBmp, new Drawing.Rectangle(0, 0, cropW, hdrH));
            contentHash = ComputeRegionHash(paneBmp, new Drawing.Rectangle(0, hdrH, cropW, Math.Max(24, cropH - hdrH)));
            detailHash = ComputeTextDetail(paneBmp, hdrH);
            return headerHash != 0UL || contentHash != 0UL;
        }
        catch
        {
            return false;
        }
    }

    public static CapturedChatPane? CaptureChatPaneForOverlay(
        IntPtr hwnd,
        int maxDim = 1200,
        long jpegQuality = 86L)
    {
        if (!TryGetChatPaneCropRect(hwnd, out var cropRect)) return null;

        int cropW = cropRect.Width;
        int cropH = cropRect.Height;
        try
        {
            using var raw = new Drawing.Bitmap(cropW, cropH, Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(raw))
            {
                g.CopyFromScreen(cropRect.Left, cropRect.Top, 0, 0,
                    new Drawing.Size(cropW, cropH), Drawing.CopyPixelOperation.SourceCopy);
            }

            int hdrH = Math.Min((int)(48 * Win32Interop.GetWindowDpiScale(hwnd)), cropH / 4);
            ulong headerHash = ComputeRegionHash(raw, new Drawing.Rectangle(0, 0, cropW, hdrH));
            ulong contentHash = ComputeRegionHash(raw, new Drawing.Rectangle(0, hdrH, cropW, Math.Max(24, cropH - hdrH)));

            // Fast safe managed LockBits copy for pixel-exact bubble snapping
            var bd = raw.LockBits(
                new Drawing.Rectangle(0, 0, cropW, cropH),
                Imaging.ImageLockMode.ReadOnly,
                Imaging.PixelFormat.Format24bppRgb);
            BubbleDetectionResult detection;
            try
            {
                int stride = bd.Stride;
                int bytesLen = Math.Abs(stride) * cropH;
                var bgr = new byte[bytesLen];
                Marshal.Copy(bd.Scan0, bgr, 0, bytesLen);
                detection = BubbleSnapper.DetectBands(bgr, cropW, cropH, Math.Abs(stride), headerSkipY: hdrH + 6);
            }
            finally
            {
                raw.UnlockBits(bd);
            }

            string jpegB64 = EncodeScaledJpegBase64(raw, maxDim, jpegQuality);
            string annotatedJpegB64 = detection.Bands.Count > 0
                ? BuildSetOfMarkJpegBase64(raw, detection.Bands, maxDim, jpegQuality)
                : string.Empty;
            return new CapturedChatPane
            {
                CropScreenRect = cropRect,
                Width = cropW,
                Height = cropH,
                HeaderHash = headerHash,
                ContentHash = contentHash,
                DetailHash = ComputeTextDetail(raw, hdrH),
                JpegBase64 = jpegB64,
                AnnotatedJpegBase64 = annotatedJpegB64,
                Bands = detection.Bands,
                CanvasR = detection.CanvasR,
                CanvasG = detection.CanvasG,
                CanvasB = detection.CanvasB
            };
        }
        catch
        {
            return null;
        }
    }

    public static string? CaptureChatPaneJpegBase64(IntPtr hwnd, int maxDim = 640, long jpegQuality = 65L)
    {
        if (!TryGetChatPaneCropRect(hwnd, out var cropRect)) return null;
        try
        {
            using var raw = new Drawing.Bitmap(cropRect.Width, cropRect.Height, Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(raw))
            {
                g.CopyFromScreen(cropRect.Left, cropRect.Top, 0, 0,
                    new Drawing.Size(cropRect.Width, cropRect.Height), Drawing.CopyPixelOperation.SourceCopy);
            }
            return EncodeScaledJpegBase64(raw, maxDim, jpegQuality);
        }
        catch
        {
            return null;
        }
    }

    public static string BuildSetOfMarkJpegBase64(
        Drawing.Bitmap raw,
        List<DetectedBubbleBand> bands,
        int maxDim = 1200,
        long jpegQuality = 86L)
    {
        using var annotated = new Drawing.Bitmap(raw.Width, raw.Height, Imaging.PixelFormat.Format24bppRgb);
        using (var g = Drawing.Graphics.FromImage(annotated))
        {
            g.DrawImageUnscaled(raw, 0, 0);
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            var yellow = Drawing.Color.FromArgb(255, 250, 204, 21);
            using var pen = new Drawing.Pen(yellow, 2f);
            using var bgBrush = new Drawing.SolidBrush(yellow);
            using var fgBrush = new Drawing.SolidBrush(Drawing.Color.Black);
            using var font = new Drawing.Font("Segoe UI", 11f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var sf = new Drawing.StringFormat
            {
                Alignment = Drawing.StringAlignment.Center,
                LineAlignment = Drawing.StringAlignment.Center
            };

            for (int i = 0; i < bands.Count; i++)
            {
                var b = bands[i];
                int rx = Math.Clamp(b.X0, 0, Math.Max(0, annotated.Width - 2));
                int ry = Math.Clamp(b.Y0, 0, Math.Max(0, annotated.Height - 2));
                int rw = Math.Clamp(b.X1 - rx, 1, Math.Max(1, annotated.Width - rx - 1));
                int rh = Math.Clamp(b.Y1 - ry, 1, Math.Max(1, annotated.Height - ry - 1));
                g.DrawRectangle(pen, rx, ry, rw, rh);

                string label = i.ToString();
                var sz = g.MeasureString(label, font);
                int tagW = Math.Max(18, (int)Math.Ceiling(sz.Width) + 4);
                int tagH = Math.Max(16, (int)Math.Ceiling(sz.Height));

                int tagX;
                if (rx >= tagW + 3)
                {
                    tagX = rx - tagW - 2;
                }
                else if (rx + rw + tagW + 3 <= annotated.Width)
                {
                    tagX = rx + rw + 2;
                }
                else
                {
                    tagX = Math.Max(0, rx + 1);
                }
                int tagY = Math.Clamp(ry, 0, Math.Max(0, annotated.Height - tagH));

                var badgeRect = new Drawing.RectangleF(tagX, tagY, tagW, tagH);
                g.FillRectangle(bgBrush, badgeRect);
                g.DrawString(label, font, fgBrush, badgeRect, sf);
            }
        }
        return EncodeScaledJpegBase64(annotated, maxDim, jpegQuality);
    }

    private static string EncodeScaledJpegBase64(Drawing.Bitmap raw, int maxDim, long jpegQuality)
    {
        double scale = Math.Min(1.0, (double)maxDim / Math.Max(raw.Width, raw.Height));
        int outW = Math.Max(64, (int)Math.Round(raw.Width * scale));
        int outH = Math.Max(64, (int)Math.Round(raw.Height * scale));

        using var scaled = new Drawing.Bitmap(outW, outH, Imaging.PixelFormat.Format24bppRgb);
        using (var g2 = Drawing.Graphics.FromImage(scaled))
        {
            g2.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g2.DrawImage(raw, new Drawing.Rectangle(0, 0, outW, outH));
        }

        var jpgCodec = Imaging.ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.FormatID == Imaging.ImageFormat.Jpeg.Guid);
        using var ms = new MemoryStream();
        if (jpgCodec != null)
        {
            using var ep = new Imaging.EncoderParameters(1);
            ep.Param[0] = new Imaging.EncoderParameter(Imaging.Encoder.Quality, jpegQuality);
            scaled.Save(ms, jpgCodec, ep);
        }
        else
        {
            scaled.Save(ms, Imaging.ImageFormat.Jpeg);
        }
        return Convert.ToBase64String(ms.ToArray());
    }

    // Spatial 8x8 bitmask of strong text-stroke edges so HammingDistance is meaningful
    // and subtle hover-background brightening (+10..+25 RGB) does NOT flip bits.
    public static ulong ComputeTextStructureHash(byte[] bgr24, int width, int height, int stride, int headerHeight)
    {
        int y0 = Math.Clamp(headerHeight + 6, 0, Math.Max(0, height - 1));
        int y1 = Math.Max(y0 + 1, height - 6);
        int x0 = Math.Min(14, Math.Max(0, width / 16));
        int x1 = Math.Max(x0 + 8, width - 28); // ignore right scrollbar / hover-reaction gutter
        int innerW = x1 - x0;
        int innerH = y1 - y0;
        if (innerW < 16 || innerH < 16 || stride < width * 3 || bgr24.Length < (long)y1 * stride)
            return 0UL;

        var cellEdges = new int[64];
        for (int y = y0; y < y1; y += 3)
        {
            int rowOff = y * stride;
            int gy = Math.Min(7, (y - y0) * 8 / innerH);
            for (int x = Math.Max(x0, 6); x < x1; x += 3)
            {
                int i = rowOff + x * 3 + 1;      // green channel
                int prev = rowOff + (x - 6) * 3 + 1;
                if (Math.Abs(bgr24[i] - bgr24[prev]) >= 75)
                {
                    int gx = Math.Min(7, (x - x0) * 8 / innerW);
                    cellEdges[gy * 8 + gx]++;
                }
            }
        }

        ulong mask = 0UL;
        for (int k = 0; k < 64; k++)
        {
            if (cellEdges[k] >= 2)
            {
                mask |= 1UL << k;
            }
        }
        return mask;
    }

    private static ulong ComputeTextDetail(Drawing.Bitmap src, int headerHeight)
    {
        var rect = new Drawing.Rectangle(0, 0, src.Width, src.Height);
        var data = src.LockBits(rect, Imaging.ImageLockMode.ReadOnly, Imaging.PixelFormat.Format24bppRgb);
        try
        {
            int absStride = Math.Abs(data.Stride);
            var buf = new byte[absStride * src.Height];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            return ComputeTextStructureHash(buf, src.Width, src.Height, absStride, headerHeight);
        }
        finally { src.UnlockBits(data); }
    }

    private static ulong ComputeRegionHash(Drawing.Bitmap src, Drawing.Rectangle region)
    {
        using var tiny = new Drawing.Bitmap(16, 4, Imaging.PixelFormat.Format24bppRgb);
        using (var g = Drawing.Graphics.FromImage(tiny))
        {
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            g.DrawImage(src, new Drawing.Rectangle(0, 0, 16, 4), region, Drawing.GraphicsUnit.Pixel);
        }

        var gray = new byte[64];
        int idx = 0;
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                var c = tiny.GetPixel(x, y);
                gray[idx++] = (byte)((c.R * 299 + c.G * 587 + c.B * 114) / 1000);
            }
        }
        return ComputePerceptualHash(gray);
    }

    public static string? TryReadUiaChatText(IntPtr hwnd, string? processName, int maxNodes = 50, int budgetMs = 35)
    {
        if (hwnd == IntPtr.Zero) return null;
        if (!string.IsNullOrEmpty(processName) &&
            processName.Contains("Telegram", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var root = AutomationElement.FromHandle(hwnd);
            if (root == null) return null;

            var sw = Stopwatch.StartNew();
            var walker = TreeWalker.ContentViewWalker;
            var stack = new Stack<AutomationElement>();
            stack.Push(root);

            var sb = new StringBuilder();
            int visited = 0;

            while (stack.Count > 0 && visited < maxNodes && sw.ElapsedMilliseconds < budgetMs)
            {
                var el = stack.Pop();
                visited++;

                string name;
                try
                {
                    name = el.Current.Name ?? string.Empty;
                }
                catch
                {
                    continue;
                }

                if (name.Length >= 4 && name.Length <= 220)
                {
                    sb.AppendLine(name.Trim());
                }

                try
                {
                    var child = walker.GetFirstChild(el);
                    int childCount = 0;
                    while (child != null && childCount < 16)
                    {
                        stack.Push(child);
                        child = walker.GetNextSibling(child);
                        childCount++;
                    }
                }
                catch
                {
                    // Ignore transient UIA exceptions
                }
            }

            var result = sb.ToString().Trim();
            return result.Length >= 12 ? result : null;
        }
        catch
        {
            return null;
        }
    }
}
