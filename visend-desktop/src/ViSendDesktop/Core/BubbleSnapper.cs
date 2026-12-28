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

        // 1. Estimate canvas background color using quantized 3D RGB histogram MODE over the INTERIOR
        // (avoids sampling left chat sidebar or right profile panel when crops slightly bleed into them)
        int intX0 = Math.Clamp((int)(width * 0.20), 0, width - 1);
        int intX1 = Math.Clamp((int)(width * 0.80), intX0 + 1, width);
        var colorBins = new Dictionary<int, int>();

        for (int y = yStart; y < height; y += 2)
        {
            int rowOff = y * stride;
            for (int x = intX0; x < intX1; x += 2)
            {
                int i = rowOff + x * 3;
                int qb = bgr24[i] & 0xFC;
                int qg = bgr24[i + 1] & 0xFC;
                int qr = bgr24[i + 2] & 0xFC;
                int key = (qr << 16) | (qg << 8) | qb;
                colorBins.TryGetValue(key, out var count);
                colorBins[key] = count + 1;
            }
        }

        byte canvasR = 15, canvasG = 23, canvasB = 34;
        int bestCount = -1;
        foreach (var (key, count) in colorBins)
        {
            if (count > bestCount)
            {
                bestCount = count;
                canvasR = (byte)((key >> 16) & 0xFF);
                canvasG = (byte)((key >> 8) & 0xFF);
                canvasB = (byte)(key & 0xFF);
            }
        }

        // 2. Auto-trim full-height sidebar / profile panel columns along left & right edges
        int rowsCount = Math.Max(1, height - yStart);
        var colFullDensity = new double[width];
        for (int x = 0; x < width; x++)
        {
            int fgCol = 0;
            for (int y = yStart; y < height; y += 2)
            {
                int i = y * stride + x * 3;
                int diff = Math.Abs(bgr24[i] - canvasB) +
                           Math.Abs(bgr24[i + 1] - canvasG) +
                           Math.Abs(bgr24[i + 2] - canvasR);
                if (diff > 16) fgCol++;
            }
            int sampledRows = (rowsCount + 1) / 2;
            colFullDensity[x] = (double)fgCol / Math.Max(1, sampledRows);
        }

        int scanX0 = Math.Min(4, width / 20);
        int leftLimit = width / 3;
        while (scanX0 < leftLimit && colFullDensity[scanX0] > 0.75)
        {
            scanX0++;
        }
        scanX0 = Math.Min(leftLimit, scanX0 + 3);

        int scanX1 = Math.Max(scanX0 + 1, width - 5);
        int rightLimit = (width * 2) / 3;
        while (scanX1 > rightLimit && colFullDensity[scanX1] > 0.75)
        {
            scanX1--;
        }
        scanX1 = Math.Max(rightLimit, scanX1 - 3);
        int scanW = Math.Max(1, scanX1 - scanX0);

        // 3. Compute per-row foreground density inside [scanX0 .. scanX1]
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

        // 4. Extract contiguous horizontal bands representing message bubbles / buttons
        double minStartDensity = Math.Min(0.12, 42.0 / scanW);
        double minContinueDensity = Math.Min(0.08, minStartDensity * 0.68);
        int maxBandHeight = Math.Max(120, (int)(height * 0.48));
        bool inBand = false;
        int bandY0 = 0;
        for (int y = yStart; y < height; y++)
        {
            bool atEnd = y == height - 1;
            if (rowDensity[y] >= minStartDensity && !inBand)
            {
                bandY0 = y;
                inBand = true;
            }
            else if (inBand && (rowDensity[y] < minContinueDensity || atEnd))
            {
                int bandY1 = rowDensity[y] < minContinueDensity ? y : height - 1;
                inBand = false;

                int bandH = bandY1 - bandY0;
                if (bandH < 18 || bandH > maxBandHeight) continue;

                // Find tight horizontal extent within this band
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
                    if (bandH <= 140 && lastX - firstX <= 160 &&
                        !HasBubbleContent(bgr24, stride, firstX, bandY0, lastX, bandY1, fillR, fillG, fillB))
                        continue;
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
        if (aiItems == null || aiItems.Count == 0 || cropWidth < 24 || cropHeight < 8) return;

        var usedBands = new HashSet<int>();
        bool defaultLightText = IsDarkBackground(canvasR, canvasG, canvasB);

        foreach (var item in aiItems)
        {
            int ay1 = Math.Clamp(item.NormY1 * cropHeight / 1000, 0, cropHeight - 8);
            int ax1 = Math.Clamp(item.NormX1 * cropWidth / 1000, 0, cropWidth - 24);
            int ay2 = Math.Clamp(item.NormY2 * cropHeight / 1000, ay1 + 8, cropHeight);
            int ax2 = Math.Clamp(item.NormX2 * cropWidth / 1000, ax1 + 24, cropWidth);
            int aiH = ay2 - ay1;
            int maxAllowedBandH = (int)Math.Max(aiH * 2.4 + 45, 160);

            int bestIdx = -1;
            int bestOverlap = 0;

            for (int i = 0; i < bands.Count; i++)
            {
                if (usedBands.Contains(i)) continue;
                var b = bands[i];
                if (b.Height > maxAllowedBandH) continue;

                int vOverlap = Math.Min(ay2, b.Y1) - Math.Max(ay1, b.Y0);
                if (vOverlap <= 6) continue;

                int hOverlap = Math.Min(ax2, b.X1) - Math.Max(ax1, b.X0);
                if (hOverlap < -24) continue;

                if (vOverlap > bestOverlap)
                {
                    bestOverlap = vOverlap;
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
                item.PxX = ax1;
                item.PxY = ay1;
                item.PxWidth = Math.Max(aiW, Math.Min(cropWidth - ax1 - 12, (int)(aiW * 1.35)));
                item.PxHeight = Math.Min(cropHeight - ay1, Math.Max(22, aiH));
                item.FillR = canvasR;
                item.FillG = canvasG;
                item.FillB = canvasB;
                item.UseLightText = defaultLightText;
            }
        }

        ResolveVerticalOverlaps(aiItems, cropHeight);
    }

    public static void ApplyIndexedBands(
        List<OverlayBubbleItem> items,
        List<DetectedBubbleBand> bands,
        int cropWidth,
        int cropHeight,
        byte canvasR,
        byte canvasG,
        byte canvasB)
    {
        if (items == null || items.Count == 0 || cropWidth < 24 || cropHeight < 8) return;

        var usedBands = new HashSet<int>();
        var unindexed = new List<OverlayBubbleItem>();

        foreach (var item in items)
        {
            if (item.BandIndex >= 0 && item.BandIndex < bands.Count && usedBands.Add(item.BandIndex))
            {
                var matched = bands[item.BandIndex];
                item.PxX = Math.Clamp(matched.X0, 0, Math.Max(0, cropWidth - 1));
                item.PxY = Math.Clamp(matched.Y0, 0, Math.Max(0, cropHeight - 1));
                item.PxWidth = Math.Min(cropWidth - item.PxX, Math.Max(42, matched.Width));
                item.PxHeight = Math.Min(cropHeight - item.PxY, Math.Max(20, matched.Height));
                item.FillR = matched.FillR;
                item.FillG = matched.FillG;
                item.FillB = matched.FillB;
                item.UseLightText = matched.IsLightText;
            }
            else
            {
                unindexed.Add(item);
            }
        }

        if (unindexed.Count > 0)
        {
            var remainingBands = bands
                .Where((_, idx) => !usedBands.Contains(idx))
                .ToList();
            SnapItemsToBands(unindexed, remainingBands, cropWidth, cropHeight, canvasR, canvasG, canvasB);
        }

        ResolveVerticalOverlaps(items, cropHeight);
    }

    private static void ResolveVerticalOverlaps(List<OverlayBubbleItem> aiItems, int cropHeight)
    {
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

        Span<int> bins = stackalloc int[3 * 256];
        bins.Clear();
        int count = 0;
        for (int y = y0; y <= y1; y += 2)
        {
            int rowOff = y * stride;
            for (int x = x0; x <= x1; x += 2)
            {
                int i = rowOff + x * 3;
                bins[bgr24[i]]++;
                bins[256 + bgr24[i + 1]]++;
                bins[512 + bgr24[i + 2]]++;
                count++;
            }
        }

        return (MedianByte(bins[512..], count, fallbackR), MedianByte(bins[256..512], count, fallbackG),
            MedianByte(bins[..256], count, fallbackB));
    }

    private static byte MedianByte(ReadOnlySpan<int> histogram, int count, byte fallback)
    {
        int middle = count / 2;
        for (int i = 0; i < histogram.Length; i++)
            if ((middle -= histogram[i]) < 0) return (byte)i;
        return fallback;
    }

    // A small diffuse glow or shadow can form its own band. Keep a candidate
    // when it has a solid fill or contrasting strokes spread across the row.
    private static bool HasBubbleContent(byte[] pixels, int stride, int x0, int y0, int x1, int y1,
        byte r, byte g, byte b)
    {
        int solid = 0, samples = 0, min = x1, max = x0;
        for (int y = y0 + 2; y < y1 - 2; y += 2)
            for (int x = x0 + 4; x < x1 - 4; x += 2)
            {
                int i = y * stride + x * 3;
                samples++;
                if (Math.Abs(pixels[i] - b) + Math.Abs(pixels[i + 1] - g) + Math.Abs(pixels[i + 2] - r) <= 5)
                    solid++;
                if (Math.Abs(pixels[i + 1] - pixels[i - 11]) >= 64)
                {
                    min = Math.Min(min, x);
                    max = Math.Max(max, x);
                }
            }
        return solid * 4 >= samples || max - min >= 24;
    }
}
