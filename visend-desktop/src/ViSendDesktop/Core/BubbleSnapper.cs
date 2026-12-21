using System;
using System.Collections.Generic;
using System.Linq;
using ViSendDesktop.Models;

namespace ViSendDesktop.Core;

public sealed record DetectedBubbleBand(
    int X0,
    int Y0,
    int X1,
    int Y1,
    byte FillR,
    byte FillG,
    byte FillB,
    bool IsLightText
)
{
    public int Width => Math.Max(0, X1 - X0);
    public int Height => Math.Max(0, Y1 - Y0);
}

public sealed record BubbleDetectionResult(
    List<DetectedBubbleBand> Bands,
    byte CanvasR,
    byte CanvasG,
    byte CanvasB
);

public static class BubbleSnapper
{
    public static BubbleDetectionResult DetectBands(
        byte[] bgr24,
        int width,
        int height,
        int stride,
        int headerSkipY = 54)
    {
        var bands = new List<DetectedBubbleBand>();
        if (bgr24 == null || width < 80 || height < 80 || stride < width * 3)
        {
            return new BubbleDetectionResult(bands, 15, 23, 34);
        }

        int yStart = Math.Clamp(headerSkipY, 0, Math.Max(0, height - 20));
        int xMarginMin = Math.Min(6, width / 16);
        int xMarginMax = Math.Min(14, width / 10);

        // 1. Estimate canvas background color as median of left & right margins below header
        var bgB = new List<int>((height - yStart) * 8);
        var bgG = new List<int>((height - yStart) * 8);
        var bgR = new List<int>((height - yStart) * 8);

        for (int y = yStart; y < height; y += 2)
        {
            int rowOff = y * stride;
            for (int x = xMarginMin; x < xMarginMax && x < width; x++)
            {
                int i = rowOff + x * 3;
                bgB.Add(bgr24[i]);
                bgG.Add(bgr24[i + 1]);
                bgR.Add(bgr24[i + 2]);
            }
            for (int x = Math.Max(0, width - xMarginMax); x < Math.Max(0, width - xMarginMin); x++)
            {
                int i = rowOff + x * 3;
                bgB.Add(bgr24[i]);
                bgG.Add(bgr24[i + 1]);
                bgR.Add(bgr24[i + 2]);
            }
        }

        byte canvasB = MedianByte(bgB, 34);
        byte canvasG = MedianByte(bgG, 23);
        byte canvasR = MedianByte(bgR, 15);

        // 2. Compute per-row foreground density ignoring edge dividers
        int scanX0 = Math.Min(8, width / 20);
        int scanX1 = Math.Max(scanX0 + 1, width - scanX0);
        int scanW = scanX1 - scanX0;

        var rowDensity = new double[height];
        for (int y = yStart; y < height; y++)
        {
            int rowOff = y * stride;
            int fgCount = 0;
            for (int x = scanX0; x < scanX1; x++)
            {
                int i = rowOff + x * 3;
                int diff = Math.Abs(bgr24[i] - canvasB) +
                           Math.Abs(bgr24[i + 1] - canvasG) +
                           Math.Abs(bgr24[i + 2] - canvasR);
                if (diff > 16) fgCount++;
            }
            rowDensity[y] = (double)fgCount / scanW;
        }

        // 3. Extract contiguous horizontal bands representing message bubbles / buttons
        bool inBand = false;
        int bandY0 = 0;
        for (int y = yStart; y < height; y++)
        {
            bool atEnd = y == height - 1;
            if (rowDensity[y] >= 0.12 && !inBand)
            {
                bandY0 = y;
                inBand = true;
            }
            else if (inBand && (rowDensity[y] < 0.08 || atEnd))
            {
                int bandY1 = rowDensity[y] < 0.08 ? y : height - 1;
                inBand = false;

                if (bandY1 - bandY0 < 18) continue;

                // Find tight horizontal extent within this band
                int bandH = bandY1 - bandY0;
                int firstX = -1;
                int lastX = -1;
                for (int x = scanX0; x < scanX1; x++)
                {
                    int colFg = 0;
                    for (int ry = bandY0; ry < bandY1; ry++)
                    {
                        int i = ry * stride + x * 3;
                        int diff = Math.Abs(bgr24[i] - canvasB) +
                                   Math.Abs(bgr24[i + 1] - canvasG) +
                                   Math.Abs(bgr24[i + 2] - canvasR);
                        if (diff > 16) colFg++;
                    }
                    if ((double)colFg / bandH >= 0.25)
                    {
                        if (firstX < 0) firstX = x;
                        lastX = x;
                    }
                }

                if (firstX >= 0 && lastX - firstX >= 42)
                {
                    var (fillR, fillG, fillB) = SampleInteriorMedianColor(
                        bgr24, width, height, stride,
                        firstX + 6, bandY0 + 4, lastX - 6, bandY1 - 4,
                        canvasR, canvasG, canvasB);
                    bool isLightText = IsDarkBackground(fillR, fillG, fillB);
                    bands.Add(new DetectedBubbleBand(firstX, bandY0, lastX, bandY1, fillR, fillG, fillB, isLightText));
                }
            }
        }

        return new BubbleDetectionResult(bands, canvasR, canvasG, canvasB);
    }

    public static void SnapItemsToBands(
        List<OverlayBubbleItem> aiItems,
        List<DetectedBubbleBand> bands,
        int cropWidth,
        int cropHeight,
        byte canvasR,
        byte canvasG,
        byte canvasB)
    {
        if (aiItems == null || aiItems.Count == 0 || cropWidth <= 0 || cropHeight <= 0) return;

        var usedBands = new HashSet<int>();
        bool defaultLightText = IsDarkBackground(canvasR, canvasG, canvasB);

        foreach (var item in aiItems)
        {
            int ay1 = Math.Clamp(item.NormY1 * cropHeight / 1000, 0, cropHeight - 4);
            int ax1 = Math.Clamp(item.NormX1 * cropWidth / 1000, 0, cropWidth - 4);
            int ay2 = Math.Clamp(item.NormY2 * cropHeight / 1000, ay1 + 8, cropHeight);
            int ax2 = Math.Clamp(item.NormX2 * cropWidth / 1000, ax1 + 24, cropWidth);

            int bestIdx = -1;
            int bestOverlap = 0;

            for (int i = 0; i < bands.Count; i++)
            {
                if (usedBands.Contains(i)) continue;
                var b = bands[i];
                int ov = Math.Min(ay2, b.Y1) - Math.Max(ay1, b.Y0);
                if (ov > 6 && ov > bestOverlap)
                {
                    bestOverlap = ov;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                usedBands.Add(bestIdx);
                var matched = bands[bestIdx];
                item.PxX = Math.Max(0, matched.X0);
                item.PxY = Math.Max(0, matched.Y0);
                item.PxWidth = Math.Min(cropWidth - item.PxX, Math.Max(42, matched.Width));
                item.PxHeight = Math.Min(cropHeight - item.PxY, Math.Max(20, matched.Height));
                item.FillR = matched.FillR;
                item.FillG = matched.FillG;
                item.FillB = matched.FillB;
                item.UseLightText = matched.IsLightText;
            }
            else
            {
                // Fallback for flat-canvas apps (e.g. Discord, games, plain text): conservative width expansion
                int aiW = ax2 - ax1;
                int aiH = ay2 - ay1;
                item.PxX = ax1;
                item.PxY = ay1;
                item.PxWidth = Math.Max(aiW, Math.Min(cropWidth - ax1 - 12, (int)(aiW * 1.35)));
                item.PxHeight = Math.Max(22, aiH);
                item.FillR = canvasR;
                item.FillG = canvasG;
                item.FillB = canvasB;
                item.UseLightText = defaultLightText;
            }
        }

        // Prevent minor vertical overlap between consecutive snapped items
        var ordered = aiItems.OrderBy(i => i.PxY).ToList();
        for (int i = 1; i < ordered.Count; i++)
        {
            var prev = ordered[i - 1];
            var cur = ordered[i];
            int prevBottom = prev.PxY + prev.PxHeight;
            if (cur.PxY < prevBottom + 2)
            {
                bool horizOverlap = Math.Min(prev.PxX + prev.PxWidth, cur.PxX + cur.PxWidth) -
                                    Math.Max(prev.PxX, cur.PxX) > 10;
                if (horizOverlap)
                {
                    int shift = (prevBottom + 2) - cur.PxY;
                    if (prev.PxHeight - shift >= 20)
                    {
                        prev.PxHeight -= shift;
                    }
                    else
                    {
                        cur.PxY = Math.Min(cropHeight - 20, prevBottom + 2);
                    }
                }
            }
        }
    }

    public static bool IsDarkBackground(byte r, byte g, byte b) =>
        (0.299 * r + 0.587 * g + 0.114 * b) < 145.0;

    private static (byte R, byte G, byte B) SampleInteriorMedianColor(
        byte[] bgr24,
        int width,
        int height,
        int stride,
        int x0,
        int y0,
        int x1,
        int y1,
        byte fallbackR,
        byte fallbackG,
        byte fallbackB)
    {
        x0 = Math.Clamp(x0, 0, Math.Max(0, width - 1));
        x1 = Math.Clamp(x1, x0, Math.Max(x0, width - 1));
        y0 = Math.Clamp(y0, 0, Math.Max(0, height - 1));
        y1 = Math.Clamp(y1, y0, Math.Max(y0, height - 1));

        var bs = new List<int>();
        var gs = new List<int>();
        var rs = new List<int>();

        for (int y = y0; y <= y1; y += 2)
        {
            int rowOff = y * stride;
            for (int x = x0; x <= x1; x += 2)
            {
                int i = rowOff + x * 3;
                bs.Add(bgr24[i]);
                gs.Add(bgr24[i + 1]);
                rs.Add(bgr24[i + 2]);
            }
        }

        return (MedianByte(rs, fallbackR), MedianByte(gs, fallbackG), MedianByte(bs, fallbackB));
    }

    private static byte MedianByte(List<int> values, byte fallback)
    {
        if (values.Count == 0) return fallback;
        values.Sort();
        return (byte)Math.Clamp(values[values.Count / 2], 0, 255);
    }
}
