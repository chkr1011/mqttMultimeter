using System.Collections.ObjectModel;
using System.Text;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Charting;
using MQTTnet;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ReactiveUI;

namespace mqttMultimeter.Pages.PayloadCharts;

/// <summary>
/// Two-tab modal overlay for selecting a target chart (or creating a new one), choosing detected
/// properties, or typing a custom Json.NET JSONPath expression with live match evaluation.
/// </summary>
public sealed class PlotPayloadDialogViewModel : BaseViewModel
{
    readonly byte[] _samplePayload;
    readonly IReadOnlyList<(DateTime Timestamp, byte[] Payload)> _seedHistory;
    readonly IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? _seedMessages;
    readonly List<PlottableFieldChoiceViewModel> _allChoices = [];
    readonly Action<IReadOnlyList<PlotPayloadRequest>> _onConfirm;
    readonly Action _onCancel;

    public PlotPayloadDialogViewModel(
        string topic,
        byte[] samplePayload,
        IReadOnlyList<(DateTime Timestamp, byte[] Payload)> seedHistory,
        Action<IReadOnlyList<PlotPayloadRequest>> onConfirm,
        Action onCancel,
        IReadOnlyList<PlotTargetChartOption>? existingCharts = null,
        Guid? defaultTargetChartId = null,
        IReadOnlyList<(DateTime Timestamp, MqttApplicationMessage Message)>? seedMessages = null)
    {
        Topic = topic ?? string.Empty;
        _samplePayload = samplePayload ?? [];
        _seedHistory = seedHistory ?? [];
        _seedMessages = seedMessages;
        _onConfirm = onConfirm ?? throw new ArgumentNullException(nameof(onConfirm));
        _onCancel = onCancel ?? throw new ArgumentNullException(nameof(onCancel));

        var targetOptions = new List<PlotTargetChartOption>();
        if (existingCharts is { Count: > 0 })
        {
            targetOptions.AddRange(existingCharts);
        }

        var createNewOption = PlotTargetChartOption.CreateNew();
        targetOptions.Add(createNewOption);
        TargetChartOptions = targetOptions;

        SelectedTargetChart = existingCharts is { Count: > 0 }
            ? (targetOptions.FirstOrDefault(o => o.ChartId == defaultTargetChartId) ?? targetOptions[0])
            : createNewOption;
        NewChartName = PayloadChartsPageViewModel.BuildDefaultChartName(Topic);

        var discovered = PayloadValueExtractor.DiscoverPlottableFields(_samplePayload);
        for (var i = 0; i < discovered.Count; i++)
        {
            var choice = new PlottableFieldChoiceViewModel(discovered[i], isSelected: i == 0);
            choice.SelectionChanged += NotifySelectionChanged;
            _allChoices.Add(choice);
        }

        RebuildFilteredChoices();
        PayloadPreviewText = BuildFormattedPreview(_samplePayload);
        SelectedTabIndex = _allChoices.Count > 0 ? 0 : 1;

        if (_allChoices.Count > 0 && !string.IsNullOrEmpty(_allChoices[0].JsonPath))
        {
            CustomJsonPath = _allChoices[0].JsonPath;
        }
        else
        {
            UpdateCustomPathPreview();
        }
    }

    public string Topic { get; }

    public IReadOnlyList<PlotTargetChartOption> TargetChartOptions { get; }

    public PlotTargetChartOption SelectedTargetChart
    {
        get;
        set
        {
            if (value is null || Equals(field, value))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsCreatingNewChart));
        }
    }

    public bool IsCreatingNewChart => SelectedTargetChart.IsCreateNew;

    public string NewChartName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public string BufferedHistoryBadgeText =>
        _seedHistory.Count == 1 ? "1 buffered sample" : $"{_seedHistory.Count:N0} buffered samples";

    public ObservableCollection<PlottableFieldChoiceViewModel> FilteredChoices { get; } = [];

    public bool HasAnyDetectedProperties => _allChoices.Count > 0;

    public bool HasVisibleDetectedProperties => FilteredChoices.Count > 0;

    public string DetectedTabHeader =>
        _allChoices.Count > 0 ? $"Detected Properties ({_allChoices.Count})" : "Detected Properties";

    public int SelectedTabIndex
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsDetectedTabSelected));
            this.RaisePropertyChanged(nameof(IsCustomPathTabSelected));
            this.RaisePropertyChanged(nameof(PrimaryActionText));
            this.RaisePropertyChanged(nameof(CanExecutePrimaryAction));
        }
    }

    public bool IsDetectedTabSelected => SelectedTabIndex == 0;

    public bool IsCustomPathTabSelected => SelectedTabIndex == 1;

    public string PropertyFilterText
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            RebuildFilteredChoices();
        }
    } = string.Empty;

    public int SelectedPropertyCount => _allChoices.Count(c => c.IsSelected);

    public string CustomJsonPath
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            UpdateCustomPathPreview();
            this.RaisePropertyChanged(nameof(CanExecutePrimaryAction));
        }
    } = string.Empty;

    public string CustomSeriesLabel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public int CustomAxisIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsCustomPathMatched
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string CustomPathPreviewText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public PlottableFieldKind? CustomPathMatchedKind { get; private set; }

    public string PayloadPreviewText { get; }

    public bool HasPayloadPreview => !string.IsNullOrEmpty(PayloadPreviewText);

    public string PrimaryActionText => IsCustomPathTabSelected
        ? "Plot Custom Path"
        : (SelectedPropertyCount > 0 ? $"Plot Selected ({SelectedPropertyCount})" : "Plot Selected");

    public bool CanExecutePrimaryAction => IsCustomPathTabSelected
        ? !string.IsNullOrWhiteSpace(CustomJsonPath)
        : SelectedPropertyCount > 0;

    public void SelectAllVisible()
    {
        foreach (var choice in FilteredChoices)
        {
            choice.IsSelected = true;
        }
    }

    public void ClearSelection()
    {
        foreach (var choice in _allChoices)
        {
            choice.IsSelected = false;
        }
    }

    public void CopyPathToCustomTab(PlottableFieldChoiceViewModel? choice)
    {
        if (choice is null)
        {
            return;
        }

        CustomJsonPath = choice.JsonPath;
        CustomAxisIndex = choice.UseRightAxis ? 1 : 0;
        SelectedTabIndex = 1;
    }

    public void ConfirmPrimaryAction()
    {
        if (IsCustomPathTabSelected)
        {
            ConfirmCustomPath();
        }
        else
        {
            ConfirmSelectedProperties();
        }
    }

    public void ConfirmSelectedProperties()
    {
        var selected = _allChoices.Where(c => c.IsSelected).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        var (targetChartId, newChartName) = ResolveTargetChart();
        var requests = new List<PlotPayloadRequest>(selected.Count);
        for (var i = 0; i < selected.Count; i++)
        {
            var c = selected[i];
            requests.Add(new PlotPayloadRequest(
                Topic,
                string.IsNullOrEmpty(c.JsonPath) ? null : c.JsonPath,
                _seedHistory,
                c.Field.Kind,
                c.UseRightAxis ? ChartYAxis.Right : ChartYAxis.Left,
                ActivatePage: i == selected.Count - 1,
                TargetChartId: targetChartId,
                NewChartName: newChartName,
                SeedMessages: _seedMessages));
        }

        _onConfirm(requests);
    }

    public void ConfirmCustomPath()
    {
        if (string.IsNullOrWhiteSpace(CustomJsonPath))
        {
            return;
        }

        var path = CustomJsonPath.Trim();
        var axis = CustomAxisIndex == 1 ? ChartYAxis.Right : ChartYAxis.Left;
        var label = string.IsNullOrWhiteSpace(CustomSeriesLabel) ? null : CustomSeriesLabel.Trim();
        var (targetChartId, newChartName) = ResolveTargetChart();

        _onConfirm(
        [
            new PlotPayloadRequest(
                Topic,
                path,
                _seedHistory,
                CustomPathMatchedKind,
                axis,
                ActivatePage: true,
                CustomLabel: label,
                TargetChartId: targetChartId,
                NewChartName: newChartName,
                SeedMessages: _seedMessages)
        ]);
    }

    public void ConfirmRawTopic()
    {
        var (targetChartId, newChartName) = ResolveTargetChart();

        _onConfirm(
        [
            new PlotPayloadRequest(
                Topic,
                null,
                _seedHistory,
                null,
                ChartYAxis.Left,
                ActivatePage: true,
                TargetChartId: targetChartId,
                NewChartName: newChartName,
                SeedMessages: _seedMessages)
        ]);
    }

    (Guid? TargetChartId, string? NewChartName) ResolveTargetChart()
    {
        if (IsCreatingNewChart)
        {
            var chartName = string.IsNullOrWhiteSpace(NewChartName)
                ? PayloadChartsPageViewModel.BuildDefaultChartName(Topic)
                : NewChartName.Trim();
            return (Guid.NewGuid(), chartName);
        }

        return (SelectedTargetChart.ChartId, null);
    }

    public void Cancel() => _onCancel();

    void RebuildFilteredChoices()
    {
        FilteredChoices.Clear();
        var query = PropertyFilterText.Trim();

        foreach (var choice in _allChoices)
        {
            if (string.IsNullOrEmpty(query) ||
                choice.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                choice.PreviewValue.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FilteredChoices.Add(choice);
            }
        }

        this.RaisePropertyChanged(nameof(HasVisibleDetectedProperties));
    }

    void UpdateCustomPathPreview()
    {
        var result = PayloadValueExtractor.EvaluateJsonPathPreview(_samplePayload, CustomJsonPath);
        IsCustomPathMatched = result.IsMatched;
        CustomPathPreviewText = result.DisplayText;
        CustomPathMatchedKind = result.Kind;
    }

    void NotifySelectionChanged()
    {
        this.RaisePropertyChanged(nameof(SelectedPropertyCount));
        this.RaisePropertyChanged(nameof(PrimaryActionText));
        this.RaisePropertyChanged(nameof(CanExecutePrimaryAction));
    }

    static string BuildFormattedPreview(byte[] payload)
    {
        if (payload.Length == 0)
        {
            return string.Empty;
        }

        const int maxPreviewChars = 16_000;
        string raw;
        try
        {
            raw = Encoding.UTF8.GetString(payload).Trim();
        }
        catch
        {
            return "(Binary payload — cannot preview as JSON)";
        }

        if (raw.Length > 0 && raw[0] is '{' or '[')
        {
            try
            {
                var token = JToken.Parse(raw);
                var formatted = token.ToString(Formatting.Indented);
                return formatted.Length <= maxPreviewChars
                    ? formatted
                    : formatted[..maxPreviewChars] + "\n… (truncated)";
            }
            catch
            {
                // Fall back to raw text below.
            }
        }

        return raw.Length <= maxPreviewChars ? raw : raw[..maxPreviewChars] + "\n… (truncated)";
    }
}
