using System.Globalization;
using System.Text;
using mqttMultimeter.Controls.Charts;

namespace mqttMultimeter.Services.Charting;

public sealed record CsvExportSeries(
    string Label,
    IReadOnlyList<ChartDataPoint> Points,
    Func<double, string>? ValueFormatter = null);

/// <summary>
/// Exports one or more time-series into a clean ISO-8601 UTC CSV table.
/// </summary>
public static class PayloadChartCsvExporter
{
    public static string ExportToString(IReadOnlyList<CsvExportSeries> seriesList)
    {
        ArgumentNullException.ThrowIfNull(seriesList);

        var sb = new StringBuilder();
        sb.Append("Timestamp");
        foreach (var s in seriesList)
        {
            sb.Append(',');
            sb.Append(EscapeCsv(s.Label));
        }

        sb.AppendLine();

        // Merge all unique timestamps in ascending order.
        var byTimestamp = new SortedDictionary<long, string[]>();
        for (var col = 0; col < seriesList.Count; col++)
        {
            var s = seriesList[col];
            foreach (var pt in s.Points)
            {
                var ticks = pt.Timestamp.ToUniversalTime().Ticks;
                if (!byTimestamp.TryGetValue(ticks, out var row))
                {
                    row = new string[seriesList.Count];
                    byTimestamp[ticks] = row;
                }

                row[col] = s.ValueFormatter is not null
                    ? s.ValueFormatter(pt.Value)
                    : pt.Value.ToString("G17", CultureInfo.InvariantCulture);
            }
        }

        foreach (var (ticks, row) in byTimestamp)
        {
            var ts = new DateTimeOffset(ticks, TimeSpan.Zero);
            sb.Append(ts.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            for (var col = 0; col < row.Length; col++)
            {
                sb.Append(',');
                if (!string.IsNullOrEmpty(row[col]))
                {
                    sb.Append(EscapeCsv(row[col]));
                }
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }
}
