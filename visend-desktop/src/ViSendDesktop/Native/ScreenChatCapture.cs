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

    private static (IntPtr Hwnd, Win32Interop.RECT Frame, long At, int Left, int Right) _columns;

    private static (int Left, int Right) GetTelegramColumns(IntPtr hwnd, Win32Interop.RECT frame, double dpi)
    {
        long now = Environment.TickCount64;
        if (_columns.Hwnd == hwnd && _columns.Frame.Equals(frame) && now - _columns.At < 1200)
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
            return new CapturedChatPane
            {
                CropScreenRect = cropRect,
                Width = cropW,
                Height = cropH,
                HeaderHash = headerHash,
                ContentHash = contentHash,
                DetailHash = ComputeTextDetail(raw, hdrH),
                JpegBase64 = jpegB64,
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

    // A coarse 16x4 thumbnail often looks identical after a short message changes.
    // Sample high-contrast strokes locally; keep just a fingerprint, never the pixels.
    private static ulong ComputeTextDetail(Drawing.Bitmap src, int headerHeight)
    {
        ulong hash = 14695981039346656037UL;
        var rect = new Drawing.Rectangle(0, 0, src.Width, src.Height);
        var data = src.LockBits(rect, Imaging.ImageLockMode.ReadOnly, Imaging.PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[src.Width * 3];
            for (int y = headerHeight + 6; y < src.Height - 6; y += 4)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int i = 25; i < row.Length - 24; i += 9)
                {
                    // Green-channel contrast is a cheap approximation of luminance.
                    if (Math.Abs(row[i] - row[i - 6]) < 60) continue;
                    hash = unchecked((hash ^ (uint)(y * row.Length + i)) * 1099511628211UL);
                }
            }
        }
        finally { src.UnlockBits(data); }
        return hash;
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
