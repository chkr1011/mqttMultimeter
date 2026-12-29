namespace mqttMultimeter.Services.Charting;

/// <summary>
/// Thread-safe bidirectional mapper between discrete string states (e.g. ON/OFF, online/offline,
/// idle/heating/cooling) and numeric levels for stepped time-series plotting.
/// </summary>
public sealed class DiscreteStateMapper
{
    static readonly Dictionary<string, (double Level, string CanonicalLabel)> WellKnownBinaryStates =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["false"] = (0, "false"),
            ["true"] = (1, "true"),
            ["off"] = (0, "OFF"),
            ["on"] = (1, "ON"),
            ["offline"] = (0, "offline"),
            ["online"] = (1, "online"),
            ["closed"] = (0, "closed"),
            ["open"] = (1, "open"),
            ["inactive"] = (0, "inactive"),
            ["active"] = (1, "active"),
            ["low"] = (0, "low"),
            ["high"] = (1, "high"),
            ["no"] = (0, "no"),
            ["yes"] = (1, "yes"),
            ["disabled"] = (0, "disabled"),
            ["enabled"] = (1, "enabled"),
            ["disconnected"] = (0, "disconnected"),
            ["connected"] = (1, "connected"),
            ["stopped"] = (0, "stopped"),
            ["running"] = (1, "running"),
            ["unlocked"] = (0, "unlocked"),
            ["locked"] = (1, "locked")
        };

    readonly Lock _gate = new();
    readonly Dictionary<string, double> _stateToLevel = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int, string> _levelToLabel = new();
    int _nextCustomLevel;

    public static bool TryParseWellKnownBinaryState(string? text, out double level, out string canonicalLabel)
    {
        level = 0;
        canonicalLabel = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (WellKnownBinaryStates.TryGetValue(text.Trim(), out var entry))
        {
            level = entry.Level;
            canonicalLabel = entry.CanonicalLabel;
            return true;
        }

        return false;
    }

    public double MapState(string rawState)
    {
        var trimmed = rawState.Trim();
        lock (_gate)
        {
            if (_stateToLevel.TryGetValue(trimmed, out var existing))
            {
                return existing;
            }

            if (TryParseWellKnownBinaryState(trimmed, out var binaryLevel, out var canonical))
            {
                var intLevel = (int)binaryLevel;
                _stateToLevel[trimmed] = binaryLevel;
                _levelToLabel[intLevel] = canonical;
                if (_nextCustomLevel <= intLevel)
                {
                    _nextCustomLevel = intLevel + 1;
                }

                return binaryLevel;
            }

            while (_levelToLabel.ContainsKey(_nextCustomLevel))
            {
                _nextCustomLevel++;
            }

            var assigned = _nextCustomLevel++;
            _stateToLevel[trimmed] = assigned;
            _levelToLabel[assigned] = trimmed;
            return assigned;
        }
    }

    public string FormatLevel(double value)
    {
        var rounded = (int)Math.Round(value);
        if (Math.Abs(value - rounded) > 0.05)
        {
            return value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        lock (_gate)
        {
            if (_levelToLabel.TryGetValue(rounded, out var label))
            {
                return $"{label} ({rounded})";
            }
        }

        return rounded.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public string FormatShortAxisLabel(double value)
    {
        var rounded = (int)Math.Round(value);
        if (Math.Abs(value - rounded) > 0.05)
        {
            return string.Empty;
        }

        lock (_gate)
        {
            if (_levelToLabel.TryGetValue(rounded, out var label))
            {
                return label.Length <= 10 ? label : label[..9] + "…";
            }
        }

        return rounded.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public void Clear()
    {
        lock (_gate)
        {
            _stateToLevel.Clear();
            _levelToLabel.Clear();
            _nextCustomLevel = 0;
        }
    }
}
