using System.Globalization;

namespace mqttMultimeter.Text;

public static class MetricNumberFormatter
{
    public static string FormatNumber(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000_000)
        {
            return (value / 1_000_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "G";
        }

        if (abs >= 1_000_000)
        {
            return (value / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }

        if (abs >= 10_000)
        {
            return (value / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
        }

        if (Math.Abs(value - Math.Round(value)) < 0.005)
        {
            return Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string FormatCompactCount(long count)
    {
        return count switch
        {
            < 1_000 => count.ToString(CultureInfo.InvariantCulture),
            < 1_000_000 => (count / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k",
            < 1_000_000_000 => (count / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M",
            _ => (count / 1_000_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "G"
        };
    }

    public static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalDays >= 1)
        {
            return $"{(int)ts.TotalDays}d {ts.Hours}h {ts.Minutes}m";
        }

        if (ts.TotalHours >= 1)
        {
            return $"{ts.Hours}h {ts.Minutes}m {ts.Seconds}s";
        }

        return $"{ts.Minutes}m {ts.Seconds}s";
    }

    public static string FormatSecondsWithDuration(uint seconds)
    {
        if (seconds == 0)
        {
            return "0 s";
        }

        var formatted = seconds.ToString("N0", CultureInfo.InvariantCulture);
        if (seconds < 60)
        {
            return $"{formatted} s";
        }

        return $"{formatted} s ({FormatDuration(seconds)})";
    }

    public static string FormatWithUnit(double value, string? unit, Func<double, string>? formatter = null)
    {
        var formatted = (formatter ?? FormatNumber)(value);
        return string.IsNullOrEmpty(unit) ? formatted : $"{formatted} {unit}";
    }
}
