namespace ViSendDesktop.Core;

// Telegram leaves narrow gutters around the conversation even when most of the
// viewport is covered by a photo. A bubble's flat fill continues around its text.
// Track that fill across rows rather than the outline of everything in the row.
public static class TelegramBubbles
{
    private readonly record struct Row(int Y, int Left, int Right, int Count);

    private static int Color(byte[] data, int i) => data[i] | data[i + 1] << 8 | data[i + 2] << 16;

    public static BubbleDetectionResult Detect(byte[] data, int width, int height, int stride, int start)
    {
        var bands = new List<DetectedBubbleBand>();
        start = Math.Max(start, 0);
        if (width < 80 || height - start < 18 || stride < width * 3 || data.Length < (long)stride * height)
            return new(bands, 14, 22, 33);

        // Count at most one vote per side per row, so the width of an attachment
        // cannot dominate. Also find fills with flat runs above or below the glyphs.
        var sides = new Dictionary<int, int>();
        var flat = new Dictionary<int, int>();
        int margin = Math.Min(56, width / 7);
        var leftColors = new HashSet<int>();
        var rightColors = new HashSet<int>();
        for (int y = start; y < height; y++)
        {
            leftColors.Clear();
            rightColors.Clear();
            int row = y * stride;
            for (int x = 0; x < width;)
            {
                int x0 = x;
                int fill = Color(data, row + x * 3);
                while (++x < width && Color(data, row + x * 3) == fill) { }
                if (x - x0 < 3) continue;
                if (x0 < margin) leftColors.Add(fill);
                if (x > width - margin) rightColors.Add(fill);
                if (x - x0 >= 36) flat[fill] = flat.GetValueOrDefault(fill) + 1;
            }
            foreach (var color in leftColors)
                if (rightColors.Contains(color))
                    sides[color] = sides.GetValueOrDefault(color) + 1;
        }

        int canvas = sides.Count != 0 ? sides.MaxBy(p => p.Value).Key :
            flat.Count != 0 ? flat.MaxBy(p => p.Value).Key : 0x0e1621;
        byte r = (byte)(canvas >> 16), g = (byte)(canvas >> 8), b = (byte)canvas;
        bool dark = BubbleSnapper.IsDarkBackground(r, g, b);
        var fills = flat.Where(p => p.Key != canvas && p.Value >= 3)
            .OrderByDescending(p => p.Value).Take(12)
            .ToDictionary(p => p.Key, _ => new List<Row>());

        // Accumulate spans only for candidate fills. Isolated scrollbar, border
        // and reaction pixels cannot enlarge a bubble horizontally.
        for (int y = start; y < height; y++)
        {
            int offset = y * stride;
            for (int x = 0; x < width;)
            {
                int x0 = x;
                int fill = Color(data, offset + x * 3);
                while (++x < width && Color(data, offset + x * 3) == fill) { }
                if (x - x0 < 2 || fill == canvas || !fills.TryGetValue(fill, out var rows)) continue;
                if (rows.Count == 0 || rows[^1].Y != y)
                    rows.Add(new Row(y, x0, x, x - x0));
                else
                {
                    var prev = rows[^1];
                    rows[^1] = new Row(y, prev.Left, x, prev.Count + x - x0);
                }
            }
        }
        foreach (var (fill, rows) in fills)
        {
            byte fr = (byte)(fill >> 16), fg = (byte)(fill >> 8), fb = (byte)fill;
            bool lightText = BubbleSnapper.IsDarkBackground(fr, fg, fb);
            // Reject bright documents in dark chats and dark media in light chats.
            if ((dark && fr > 204 && fg > 204 && fb > 204) ||
                (!dark && fr < 48 && fg < 48 && fb < 48)) continue;
            for (int i = 0; i < rows.Count;)
            {
                if (rows[i].Count < 23) { i++; continue; }
                int first = i++;
                int left = rows[first].Left, right = rows[first].Right;
                long area = rows[first].Count;
                while (i < rows.Count && rows[i].Y == rows[i - 1].Y + 1 && rows[i].Count >= 13 &&
                       Math.Min(rows[i].Right, right) - Math.Max(rows[i].Left, left) >= 12)
                {
                    left = Math.Min(left, rows[i].Left);
                    right = Math.Max(right, rows[i].Right);
                    area += rows[i++].Count;
                }
                int top = rows[first].Y, bottom = rows[i - 1].Y + 1;
                int h = bottom - top;
                if (h < 20) continue;
                // Tails protrude on the last few rows. Use the main, straight edge instead.
                var block = rows.GetRange(first, h);
                left = block.Select(row => row.Left).Order().ElementAt(h / 4);
                right = block.Select(row => row.Right).OrderDescending().ElementAt(h / 4);
                int w = right - left;
                if (w < 42 || w >= width - 5 || area < 0.48 * w * h) continue;
                // A text bubble has a flat top/bottom or a long side strip and
                // fairly regular margins. This rejects complex icons/photos.
                // Small nearly-square stickers can have almost solid color but curved sides.
                int tolerance = w < h * 1.6 ? 1 : 4;
                int straight = 0, solidRows = 0;
                for (int j = first; j < i; j++)
                {
                    if (Math.Abs(rows[j].Left - left) <= tolerance && Math.Abs(rows[j].Right - right) <= tolerance) straight++;
                    if (rows[j].Count >= w * 0.85) solidRows++;
                }
                if (straight < h * 0.45 || solidRows < 3) continue;
                if (h >= 96 && !HasTextLines(data, stride, left, right, top, bottom, fg)) continue;
                bands.Add(new(left, top, right, bottom, fr, fg, fb, lightText));
            }
        }

        bands.Sort((a, b) => a.Y0.CompareTo(b.Y0));
        var result = new List<DetectedBubbleBand>();
        foreach (var band in bands)
        {
            if (result.Count > 0 && result[^1].Y1 > band.Y0)
            {
                if (result[^1].Width * result[^1].Height < band.Width * band.Height)
                    result[^1] = band;
                continue;
            }
            result.Add(band);
        }
        return new(result, r, g, b);
    }

    private static bool HasTextLines(byte[] pixels, int stride, int left, int right, int top, int bottom, byte green)
    {
        int blank = 0, text = 0;
        for (int y = top; y < bottom; y++)
        {
            int edges = 0;
            for (int x = left + 6; x < right - 6; x += 2)
                if (Math.Abs(pixels[y * stride + x * 3 + 1] - green) > 70) edges++;
            if (edges >= 4) { blank = 0; text++; }
            else if (++blank > 54) return false;
        }
        return text > (bottom - top) / 5;
    }
}
