using System;
using System.Drawing;

// Partition each native hit region without creating any extra model settings.
// Keep these formulas in sync with mac/RealmDial.m.
internal sealed class Scale
{
    public readonly int Count;
    public readonly double[] Dots = new double[11];
    public readonly int[] Remembered;
    public Scale(int count)
    {
        if (count < 2 || count > 9) throw new ArgumentOutOfRangeException("count");
        Count = count;
        Remembered = new int[count];
        for (int b = 0; b < count; b++)
        {
            int first = Remembered[b] = Start(b);
            int n = Start(b+1) - first;
            double lo = Math.Max(0, b - .5), hi = Math.Min(count - 1, b + .5);
            for (int i = 0; i < n; i++)
                Dots[first+i] = (lo + (hi-lo) * (i+.5) / n) / (count-1);
        }
        if (count == 6)
            Dots = new double[] {0,.063,.15,.25,.35,.45,.55,.65,.75,.85,1};
    }
    private int Start(int b) { return (11 / Count) * b + Math.Min(b, 11 % Count); }
    public int Band(int stage)
    {
        int i = 0;
        while (i+1 < Count && Start(i+1) <= stage) i++;
        return i;
    }
    public int Stage(double fraction)
    {
        double x = Math.Min(1, Math.Max(0, fraction)) * (Count-1);
        int b = (int)Math.Floor(x+.5), first = Start(b), n = Start(b+1)-first;
        if (Count == 6)
            return first + (n>1 && x >= (b==0 ? .1575 : b) ? 1 : 0);
        double lo = Math.Max(0, b-.5), hi = Math.Min(Count-1, b+.5);
        return first + Math.Min(n-1, (int)Math.Floor((x-lo)*n/(hi-lo)));
    }
    public static double Fraction(Rectangle rail, double x, double inset)
    {
        return Math.Max(0, Math.Min(1, (x - rail.X - inset) / (rail.Width - 2*inset)));
    }
    public static Rectangle Place(Rectangle rail, double inset, bool full)
    {
        double scale = (rail.Width - 2*inset) / 492;
        return new Rectangle((int)Math.Round(rail.Left+inset-42*scale),
            (int)Math.Round(rail.Top+rail.Height*.5-(full ? 453 : 38)*scale),
            (int)Math.Round(576*scale), (int)Math.Round((full ? 496 : 76)*scale));
    }
}
