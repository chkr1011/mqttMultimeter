using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.TrafficProfiler;

namespace mqttMultimeter.Pages.BrokerDashboard;

internal sealed class SysMetricDetailCoordinator
{
    readonly List<SysMetricDetailViewModel> _detachedDetails = [];

    public event EventHandler? ActiveDetailChanged;

    public event Action<SysMetricDetailViewModel>? DetachDetailWindowRequested;

    public SysMetricDetailViewModel? ActiveDetail { get; private set; }

    public IReadOnlyList<SysMetricDetailViewModel> DetachedDetails => _detachedDetails;

    public void OpenCardDetail(SysMetricCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var hasSecondary = card.SecondaryPoints.Count > 0;
        var detail = new SysMetricDetailViewModel(
            card.Title,
            card.Subtitle,
            card.Unit,
            card.Mode,
            card.FormatValue,
            card.GetSnapshot,
            hasSecondary ? card.GetSecondarySnapshot : null,
            hasSecondary ? "5 min avg" : null);

        ShowOverlayDetail(detail);
    }

    public void OpenRawMetricDetail(SysRawMetricViewModel rawMetric)
    {
        ArgumentNullException.ThrowIfNull(rawMetric);

        if (!rawMetric.HasNumericHistory)
        {
            return;
        }

        var detail = new SysMetricDetailViewModel(
            SysMetricParser.CreateDisplayTitle(rawMetric.Topic),
            rawMetric.Topic,
            null,
            SparklineMode.Area,
            SysMetricParser.GetSuggestedValueFormatter(rawMetric.Topic),
            rawMetric.GetSnapshot);

        ShowOverlayDetail(detail);
    }

    public void OpenTrafficTopicDetail(
        TrafficProfilerTopicViewModel topic,
        Action<string>? onInspectInTopicExplorer = null,
        Action<string>? onInspectInInflight = null)
    {
        ArgumentNullException.ThrowIfNull(topic);

        SysMetricDetailViewModel? detail = null;
        detail = new SysMetricDetailViewModel(
            topic.Topic,
            "Client-observed message rate",
            "msg/s",
            SparklineMode.Area,
            SysMetricParser.FormatNumber,
            topic.GetSnapshot,
            inspectInTopicExplorer: onInspectInTopicExplorer is null
                ? null
                : () =>
                {
                    if (detail is not null && !detail.IsDetached)
                    {
                        CloseDetail();
                    }

                    onInspectInTopicExplorer(topic.Topic);
                },
            inspectInInflight: onInspectInInflight is null
                ? null
                : () =>
                {
                    if (detail is not null && !detail.IsDetached)
                    {
                        CloseDetail();
                    }

                    onInspectInInflight(topic.Topic);
                });

        ShowOverlayDetail(detail);
    }

    public void DetachDetail(SysMetricDetailViewModel detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        if (ReferenceEquals(ActiveDetail, detail))
        {
            SetActiveDetail(null);
        }

        detail.IsDetached = true;
        if (!_detachedDetails.Contains(detail))
        {
            _detachedDetails.Add(detail);
        }

        DetachDetailWindowRequested?.Invoke(detail);
    }

    public void RemoveDetachedDetail(SysMetricDetailViewModel detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        _detachedDetails.Remove(detail);
    }

    public void CloseDetail() => SetActiveDetail(null);

    public void RefreshOpenDetails()
    {
        ActiveDetail?.Refresh();
        for (var i = 0; i < _detachedDetails.Count; i++)
        {
            _detachedDetails[i].Refresh();
        }
    }

    void ShowOverlayDetail(SysMetricDetailViewModel detail)
    {
        detail.CloseRequested += (_, _) => CloseDetail();
        detail.DetachRequested += (_, _) => DetachDetail(detail);
        SetActiveDetail(detail);
    }

    void SetActiveDetail(SysMetricDetailViewModel? detail)
    {
        if (ReferenceEquals(ActiveDetail, detail))
        {
            return;
        }

        ActiveDetail = detail;
        ActiveDetailChanged?.Invoke(this, EventArgs.Empty);
    }
}
