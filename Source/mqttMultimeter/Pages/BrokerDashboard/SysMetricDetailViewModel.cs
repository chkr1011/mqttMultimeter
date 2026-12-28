using mqttMultimeter.Common;
using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Text;
using ReactiveUI;

namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// ViewModel for the interactive detail chart overlay opened when clicking any KPI card or raw metric row.
/// </summary>
public sealed class SysMetricDetailViewModel : BaseViewModel
{
    readonly Func<TimeSeriesSnapshot> _primarySnapshotProvider;
    readonly Func<TimeSeriesSnapshot>? _secondarySnapshotProvider;
    readonly Func<double, string> _formatter;

    public SysMetricDetailViewModel(
        string title,
        string topic,
        string? unit,
        SparklineMode mode,
        Func<double, string> formatter,
        Func<TimeSeriesSnapshot> primarySnapshotProvider,
        Func<TimeSeriesSnapshot>? secondarySnapshotProvider = null,
        string? secondaryLabel = null,
        Action? inspectInTopicExplorer = null,
        Action? inspectInInflight = null)
    {
        Title = title;
        Topic = topic;
        Unit = unit;
        Mode = mode;
        SecondaryLabel = secondaryLabel;
        _formatter = formatter;
        _primarySnapshotProvider = primarySnapshotProvider;
        _secondarySnapshotProvider = secondarySnapshotProvider;

        TogglePauseCommand = ReactiveCommand.Create(() =>
        {
            IsPaused = !IsPaused;
            if (!IsPaused)
            {
                Refresh();
            }
        });

        CloseCommand = ReactiveCommand.Create(() => CloseRequested?.Invoke(this, EventArgs.Empty));
        DetachCommand = ReactiveCommand.Create(() => DetachRequested?.Invoke(this, EventArgs.Empty));

        if (inspectInTopicExplorer is not null)
        {
            InspectInTopicExplorerCommand = ReactiveCommand.Create(inspectInTopicExplorer);
        }

        if (inspectInInflight is not null)
        {
            InspectInInflightCommand = ReactiveCommand.Create(inspectInInflight);
        }

        Refresh();
    }

    public event EventHandler? CloseRequested;

    public event EventHandler? DetachRequested;

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> TogglePauseCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> CloseCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> DetachCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid>? InspectInTopicExplorerCommand { get; }

    public ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid>? InspectInInflightCommand { get; }

    public bool CanInspectTopic => InspectInTopicExplorerCommand is not null || InspectInInflightCommand is not null;

    public bool IsDetached
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string WindowTitle => $"{Title} — mqttMultimeter";

    public string Title { get; }

    public string Topic { get; }

    public string? Unit { get; }

    public SparklineMode Mode { get; }

    public string? SecondaryLabel { get; }

    public Func<double, string> ValueFormatter => _formatter;

    public bool IsPaused
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PauseButtonText));
        }
    }

    public string PauseButtonText => IsPaused ? "Resume" : "Pause";

    public string LatestText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string MinText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string AvgText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string P95Text
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string MaxText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public int SampleCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<ChartDataPoint> Points
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public IReadOnlyList<ChartDataPoint> SecondaryPoints
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public void Refresh()
    {
        if (IsPaused)
        {
            return;
        }

        var snapshot = _primarySnapshotProvider();
        SampleCount = snapshot.Count;
        Points = snapshot.Points;

        if (snapshot.HasData)
        {
            LatestText = MetricNumberFormatter.FormatWithUnit(snapshot.Latest, Unit, _formatter);
            MinText = MetricNumberFormatter.FormatWithUnit(snapshot.Min, Unit, _formatter);
            AvgText = MetricNumberFormatter.FormatWithUnit(snapshot.Average, Unit, _formatter);
            P95Text = MetricNumberFormatter.FormatWithUnit(snapshot.P95, Unit, _formatter);
            MaxText = MetricNumberFormatter.FormatWithUnit(snapshot.Max, Unit, _formatter);
        }
        else
        {
            LatestText = "—";
            MinText = "—";
            AvgText = "—";
            P95Text = "—";
            MaxText = "—";
        }

        if (_secondarySnapshotProvider is not null)
        {
            SecondaryPoints = _secondarySnapshotProvider().Points;
        }
    }
}
