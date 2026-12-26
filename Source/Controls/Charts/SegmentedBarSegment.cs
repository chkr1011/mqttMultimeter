using Avalonia.Media;

namespace mqttMultimeter.Controls.Charts;

/// <summary>
/// Represents a single weighted segment in a <see cref="SegmentedBarControl"/>.
/// </summary>
public sealed record SegmentedBarSegment(string Label, double Value, IBrush? Brush = null, string? ResourceKey = null);
