using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Automation;

// Called off the drawing thread, after the host has verified the foreground ZCode.exe.
// Inspect the original range control only. All input remains with ZCode.
internal static class ZCodeAdapter
{
    private const uint RootWindow = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flag);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    private static readonly string[] EffortNames = {
        "思考强度", "思考強度", "Effort", "強度", "Рассуждение", "강도",
        "Esfuerzo", "Esforço", "Intensitas penalaran", "सोचने का स्तर", "Çaba düzeyi"
    };

    private static readonly string[] EffortValues = {
        "关闭", "开启", "极低", "低", "中", "高", "极高", "最高", "极致",
        "Off", "On", "Minimal", "Low", "Medium", "High", "Extra high", "XHigh", "Max", "Ultra"
    };

    private static bool Matches(string[] known, string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 48) return false;
        string text = value.Trim();
        foreach (string item in known)
            if (String.Equals(item, text, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // A provider may omit SmallChange (NaN or zero). Do not accept a reported non-unit step.
    internal static bool TryIndex(double min, double max, double step, double current,
                                  out int band, out int bands)
    {
        band = bands = 0;
        if (min != 0 || !(max >= 1 && max <= 8) || max != Math.Truncate(max) ||
            !(current >= min && current <= max) || current != Math.Truncate(current) ||
            (!Double.IsNaN(step) && step != 0 && step != 1)) return false;
        band = (int)current;
        bands = (int)max + 1;
        return true;
    }

    internal static string DisplayValue(string text, int band, int bands)
    {
        if (Matches(EffortValues, text)) return text.Trim();
        return String.Format(CultureInfo.InvariantCulture, "{0} / {1}", band + 1, bands);
    }

    private static bool IsOver(IntPtr owner, Point point)
    {
        IntPtr hit = WindowFromPoint(point);
        return hit != IntPtr.Zero && GetAncestor(hit, RootWindow) == owner;
    }

    private static bool AtPoint(IntPtr owner, uint pid, Point point, out Rectangle rail,
                                out int band, out int bands, out string label)
    {
        rail = Rectangle.Empty;
        band = bands = 0;
        label = String.Empty;
        if (!IsOver(owner, point)) return false;
        AutomationElement item = AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y));
        // The mouse may be over the thumb or a child of the slider.
        for (int depth = 0; depth < 3 && item != null; depth++)
        {
            var info = item.Current;
            if (info.ProcessId != pid) return false;
            if (info.ControlType != ControlType.Slider)
            {
                if (depth < 2) item = TreeWalker.RawViewWalker.GetParent(item);
                continue;
            }

            if (info.IsOffscreen || !info.IsEnabled || !Matches(EffortNames, info.Name)) return false;
            var bounds = info.BoundingRectangle;
            if (bounds.IsEmpty || !(bounds.Height >= 12 && bounds.Height <= 180) ||
                !(bounds.Width >= bounds.Height * 3 && bounds.Width <= bounds.Height * 28) ||
                !bounds.Contains(point.X, point.Y)) return false;

            object pattern;
            if (!item.TryGetCurrentPattern(RangeValuePattern.Pattern, out pattern)) return false;
            var range = ((RangeValuePattern)pattern).Current;
            int index, count;
            if (range.IsReadOnly || !TryIndex(range.Minimum, range.Maximum, range.SmallChange,
                                             range.Value, out index, out count)) return false;
            string text = null;
            if (item.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                text = ((ValuePattern)pattern).Current.Value;

            Rectangle candidate = Rectangle.FromLTRB((int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top),
                                                       (int)Math.Round(bounds.Right), (int)Math.Round(bounds.Bottom));
            var center = new Point(candidate.Left + candidate.Width / 2, candidate.Top + candidate.Height / 2);
            if (GetForegroundWindow() != owner || !IsOver(owner, center)) return false;
            rail = candidate;
            band = index;
            bands = count;
            label = DisplayValue(text, index, count);
            return true;
        }
        return false;
    }

    public static bool TryRead(IntPtr owner, Point point, out Rectangle rail,
                               out int band, out int bands, out string label)
    {
        rail = Rectangle.Empty;
        band = bands = 0;
        label = String.Empty;
        uint pid;
        if (owner == IntPtr.Zero || owner != GetForegroundWindow() ||
            GetWindowThreadProcessId(owner, out pid) == 0 || pid == 0) return false;
        try
        {
            if (AtPoint(owner, pid, point, out rail, out band, out bands, out label)) return true;
            // Cover the adjacent effort caption without walking the whole application tree.
            return AtPoint(owner, pid, new Point(point.X, point.Y + 28),
                           out rail, out band, out bands, out label);
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        catch (ArgumentException) { }
        catch (UnauthorizedAccessException) { }
        catch (COMException) { }
        catch (NotSupportedException) { }
        catch (TimeoutException) { }
        return false;
    }
}
