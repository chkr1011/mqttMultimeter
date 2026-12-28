using System.Globalization;

namespace mqttMultimeter.Text;

public static class ByteSizeFormatter
{
    const double KiB = 1024d;
    const double MiB = KiB * 1024d;
    const double GiB = MiB * 1024d;

    public static string FormatBytes(double bytes)
    {
        var abs = Math.Abs(bytes);
        if (abs >= GiB)
        {
            return (bytes / GiB).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        }

        if (abs >= MiB)
        {
            return (bytes / MiB).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        }

        if (abs >= KiB)
        {
            return (bytes / KiB).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        }

        return Math.Round(bytes).ToString("0", CultureInfo.InvariantCulture) + " B";
    }

    public static string FormatExactBytes(long bytes)
    {
        var exact = bytes.ToString("N0", CultureInfo.InvariantCulture);
        return bytes switch
        {
            >= 1024L * 1024L * 1024L => string.Create(CultureInfo.InvariantCulture, $"{exact} bytes ({bytes / GiB:F2} GiB)"),
            >= 1024L * 1024L => string.Create(CultureInfo.InvariantCulture, $"{exact} bytes ({bytes / MiB:F2} MiB)"),
            >= 1024L => string.Create(CultureInfo.InvariantCulture, $"{exact} bytes ({bytes / KiB:F2} KiB)"),
            1 => "1 byte",
            _ => $"{exact} bytes"
        };
    }

    public static string FormatCompactBytes(long bytes)
    {
        return bytes switch
        {
            < 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
            < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / KiB:0.#} KB"),
            < 1024L * 1024L * 1024L => string.Create(CultureInfo.InvariantCulture, $"{bytes / MiB:0.##} MB"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / GiB:0.##} GB")
        };
    }
}
