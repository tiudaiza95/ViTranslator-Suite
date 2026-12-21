using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Windows.Automation;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace ViSendDesktop.Native;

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

    public static bool TryCaptureHeaderHash(IntPtr hwnd, out ulong hash)
    {
        hash = 0UL;
        if (!Win32Interop.TryGetWindowBounds(hwnd, out var rect)) return false;

        int w = rect.Width;
        int h = rect.Height;
        if (w < 260 || h < 180) return false;

        // Crop header area of the active chat pane (skipping sidebar when window is wide)
        int cropX = rect.Left + (w >= 680 ? (int)(w * 0.27) : (int)(w * 0.08));
        int cropRight = rect.Left + (w >= 680 ? (int)(w * 0.61) : (int)(w * 0.85));
        int cropW = Math.Max(48, cropRight - cropX);
        int cropY = rect.Top + 34;
        int cropH = Math.Min(48, Math.Max(24, h - 80));

        try
        {
            using var full = new Drawing.Bitmap(cropW, cropH, Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(full))
            {
                g.CopyFromScreen(cropX, cropY, 0, 0, new Drawing.Size(cropW, cropH), Drawing.CopyPixelOperation.SourceCopy);
            }

            using var tiny = new Drawing.Bitmap(16, 4, Imaging.PixelFormat.Format24bppRgb);
            using (var g2 = Drawing.Graphics.FromImage(tiny))
            {
                g2.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g2.DrawImage(full, new Drawing.Rectangle(0, 0, 16, 4));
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

            hash = ComputePerceptualHash(gray);
            return hash != 0UL;
        }
        catch
        {
            return false;
        }
    }

    public static string? CaptureChatPaneJpegBase64(IntPtr hwnd, int maxDim = 640, long jpegQuality = 65L)
    {
        if (!Win32Interop.TryGetWindowBounds(hwnd, out var rect)) return null;

        int w = rect.Width;
        int h = rect.Height;
        if (w < 240 || h < 200) return null;

        int leftFrac;
        int rightFrac;
        if (w >= 960)
        {
            // Wide chat app with sidebar + optional right profile panel (like Telegram Desktop)
            leftFrac = (int)(w * 0.25);
            rightFrac = (int)(w * 0.75);
        }
        else if (w >= 640)
        {
            leftFrac = (int)(w * 0.26);
            rightFrac = (int)(w * 0.97);
        }
        else
        {
            leftFrac = (int)(w * 0.04);
            rightFrac = (int)(w * 0.96);
        }

        int cropX = rect.Left + leftFrac;
        int cropW = Math.Max(160, rightFrac - leftFrac);
        int cropY = rect.Top + 32;
        int cropH = Math.Max(140, h - 86);

        try
        {
            using var raw = new Drawing.Bitmap(cropW, cropH, Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(raw))
            {
                g.CopyFromScreen(cropX, cropY, 0, 0, new Drawing.Size(cropW, cropH), Drawing.CopyPixelOperation.SourceCopy);
            }

            double scale = Math.Min(1.0, (double)maxDim / Math.Max(cropW, cropH));
            int outW = Math.Max(64, (int)Math.Round(cropW * scale));
            int outH = Math.Max(64, (int)Math.Round(cropH * scale));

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
        catch
        {
            return null;
        }
    }

    public static string? TryReadUiaChatText(IntPtr hwnd, string? processName, int maxNodes = 50, int budgetMs = 35)
    {
        if (hwnd == IntPtr.Zero) return null;
        // Telegram Desktop Qt6 exposes 0 UIA descendants by default; skip straight to Vision/cache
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
