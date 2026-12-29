namespace Llano.Core;

public readonly record struct ChartPoint(double X, double Y);

public static class ChartReduction
{
    /// <summary>
    /// Compacts one unbroken line in place and returns the new length. Each column keeps its first, lowest,
    /// highest and last points, so short temperature or speed spikes stay visible.
    /// </summary>
    public static int Reduce(Span<ChartPoint> points, double columnWidth)
    {
        int written = 0;
        for (int start = 0; start < points.Length;)
        {
            double column = Math.Floor(points[start].X / columnWidth);
            int low = start, high = start, next = start + 1;
            for (; next < points.Length && Math.Floor(points[next].X / columnWidth) == column; next++)
            {
                if (points[next].Y < points[low].Y) low = next;
                if (points[next].Y > points[high].Y) high = next;
            }

            // Copy before writing. A group's own output can overlap its input.
            int last = next - 1;
            int earlier = Math.Min(low, high), later = Math.Max(low, high);
            ChartPoint first = points[start], middle1 = points[earlier], middle2 = points[later], final = points[last];
            points[written++] = first;
            if (earlier != start) points[written++] = middle1;
            if (later != earlier) points[written++] = middle2;
            if (last != later) points[written++] = final;
            start = next;
        }
        return written;
    }
}
