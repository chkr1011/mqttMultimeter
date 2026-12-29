using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Diff;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Text;
using ReactiveUI;

namespace mqttMultimeter.Controls.PayloadDiff;

public sealed class PayloadDiffViewModel : BaseViewModel, IDisposable
{
    readonly HashSet<int> _expandedCollapsedGroups = [];
    CancellationTokenSource? _computeCts;
    PayloadDiffResult? _lastResult;
    bool _hasExplicitUserMode;
    bool _disposed;

    public PayloadDiffViewModel()
    {
        RebuildAvailableFormats();
        SyncIgnoredFieldsFromPreferences();
        PayloadDiffPreferences.Subscribe(this);
    }

    public event Action? SwapRequested;

    public event Action? UnpinBaselineRequested;

    public event Action? CloseRequested;

    public event Action<PayloadDiffViewMode, int>? ScrollToRowRequested;

    public ObservableCollection<string> AvailableFormats { get; } = [];

    public ObservableCollection<string> IgnoredFields { get; } = [];

    public ObservableCollection<UnifiedDiffLineViewModel> UnifiedLines { get; } = [];

    public ObservableCollection<SideBySideDiffRowViewModel> SideBySideRows { get; } = [];

    public ObservableCollection<JsonDiffEntryViewModel> JsonChanges { get; } = [];

    public ObservableCollection<HexDiffRowViewModel> HexRows { get; } = [];

    public PayloadDiffInput? LeftInput
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            NotifyInputsChanged();
        }
    }

    public PayloadDiffInput? RightInput
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            NotifyInputsChanged();
        }
    }

    public bool HasBothInputs => LeftInput is not null && RightInput is not null;

    public string LeftHeaderTitle => LeftInput is null
        ? "No baseline selected"
        : $"{LeftInput.Label} ({ByteSizeFormatter.FormatCompactBytes(LeftInput.Payload.Length)})";

    public string LeftHeaderTimestamp => LeftInput?.Timestamp.ToString("HH:mm:ss.fff") ?? string.Empty;

    public string RightHeaderTitle => RightInput is null
        ? "No target selected"
        : $"{RightInput.Label} ({ByteSizeFormatter.FormatCompactBytes(RightInput.Payload.Length)})";

    public string RightHeaderTimestamp => RightInput?.Timestamp.ToString("HH:mm:ss.fff") ?? string.Empty;

    public bool IsBaselinePinned
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool ShowCloseButton
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsComputing
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? DecodeWarning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasDecodeWarning));
        }
    }

    public bool HasDecodeWarning => !string.IsNullOrEmpty(DecodeWarning);

    public string EmptyStateTitle
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Select two messages to compare";

    public string EmptyStateDescription
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Select a message with a preceding message in the history, or pin any message as Baseline (Left).";

    public PayloadDiffViewMode ViewMode
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            NotifyViewModeChanged();
        }
    } = PayloadDiffViewMode.SideBySide;

    public bool IsSemanticJsonMode => ViewMode == PayloadDiffViewMode.SemanticJson;

    public bool IsSideBySideMode => ViewMode == PayloadDiffViewMode.SideBySide;

    public bool IsUnifiedMode => ViewMode == PayloadDiffViewMode.Unified;

    public bool IsHexMode => ViewMode == PayloadDiffViewMode.Hex;

    public bool IsJsonAvailable => _lastResult?.Summary.IsJson ?? false;

    public bool IsBinaryPayload => _lastResult?.Summary.IsBinary ?? false;

    public bool ShowJsonChangesView => HasBothInputs && IsSemanticJsonMode && IsJsonAvailable;

    public bool ShowSideBySideView => HasBothInputs && IsSideBySideMode && !IsBinaryPayload;

    public bool ShowUnifiedView => HasBothInputs && IsUnifiedMode && !IsBinaryPayload;

    public bool ShowHexView => HasBothInputs && (IsHexMode || IsBinaryPayload);

    public bool ShowIgnoredFieldsBar => HasBothInputs && IsJsonAvailable;

    public bool HasIgnoredFields => IgnoredFields.Count > 0;

    public string SelectedFormatName
    {
        get;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "Auto" : value;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, next);
            _expandedCollapsedGroups.Clear();
            TriggerRecompute();
        }
    } = "Auto";

    public bool UseBase64PreDecoding
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _expandedCollapsedGroups.Clear();
            TriggerRecompute();
        }
    }

    public bool SemanticJsonEnabled
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _expandedCollapsedGroups.Clear();
            TriggerRecompute();
        }
    } = true;

    public bool CollapseUnchanged
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            _expandedCollapsedGroups.Clear();
            TriggerRecompute();
        }
    } = true;

    public string NewIgnoredFieldText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? string.Empty);
    } = string.Empty;

    public bool IsIdentical => _lastResult?.Summary.IsIdentical ?? false;

    public bool HasDifferences => _lastResult is not null && !_lastResult.Summary.IsIdentical;

    public string SummaryPrimaryBadgeText
    {
        get
        {
            if (_lastResult is null)
            {
                return string.Empty;
            }

            var s = _lastResult.Summary;
            if (s.IsIdentical)
            {
                return "Identical";
            }

            if (IsHexMode || s.IsBinary)
            {
                var delta = s.ByteLengthDelta == 0 ? string.Empty : $" ({s.ByteLengthDelta:+#;-#;0} B)";
                return $"{s.HexChangedByteCount:N0} B changed{delta}";
            }

            if (s.IsJson && IsSemanticJsonMode)
            {
                var parts = new List<string>(3);
                if (s.JsonModifiedCount > 0)
                {
                    parts.Add($"~{s.JsonModifiedCount}");
                }

                if (s.JsonAddedCount > 0)
                {
                    parts.Add($"+{s.JsonAddedCount}");
                }

                if (s.JsonRemovedCount > 0)
                {
                    parts.Add($"-{s.JsonRemovedCount}");
                }

                return string.Join("  ", parts);
            }

            return $"+{s.AddedLines}  -{s.RemovedLines}";
        }
    }

    public string IgnoredCountBadgeText
    {
        get
        {
            var count = _lastResult?.Summary.IgnoredJsonFieldCount ?? 0;
            return count == 1 ? "1 field ignored" : $"{count} fields ignored";
        }
    }

    public bool HasIgnoredMatches => (_lastResult?.Summary.IgnoredJsonFieldCount ?? 0) > 0;

    public string DetectedFormatBadgeText
    {
        get
        {
            if (_lastResult is null)
            {
                return string.Empty;
            }

            var l = _lastResult.Summary.LeftDetectedFormat;
            var r = _lastResult.Summary.RightDetectedFormat;
            return string.Equals(l, r, StringComparison.Ordinal) ? l : $"{l} → {r}";
        }
    }

    public bool HasDetectedFormatBadge => !string.IsNullOrEmpty(DetectedFormatBadgeText);

    public int CurrentChangeIndex
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ChangeNavigationText));
        }
    } = -1;

    public int TotalChangeCount
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanNavigateChanges));
            this.RaisePropertyChanged(nameof(ChangeNavigationText));
        }
    }

    public bool CanNavigateChanges => TotalChangeCount > 0;

    public string ChangeNavigationText => TotalChangeCount == 0
        ? "0 / 0"
        : $"{(CurrentChangeIndex >= 0 ? CurrentChangeIndex + 1 : 0)} / {TotalChangeCount}";

    public void SetInputs(PayloadDiffInput? left, PayloadDiffInput? right, bool isBaselinePinned)
    {
        IsBaselinePinned = isBaselinePinned;
        LeftInput = left;
        RightInput = right;
        _expandedCollapsedGroups.Clear();

        if (left is null || right is null)
        {
            CancelPendingCompute();
            ClearResults();
            return;
        }

        TriggerRecompute();
    }

    public void SelectViewMode(PayloadDiffViewMode mode)
    {
        _hasExplicitUserMode = true;
        ViewMode = mode;
        RefreshNavigationCountAndHighlight(scrollToActive: false);
        this.RaisePropertyChanged(nameof(SummaryPrimaryBadgeText));
    }

    public void SelectSemanticJsonMode() => SelectViewMode(PayloadDiffViewMode.SemanticJson);

    public void SelectSideBySideMode() => SelectViewMode(PayloadDiffViewMode.SideBySide);

    public void SelectUnifiedMode() => SelectViewMode(PayloadDiffViewMode.Unified);

    public void SelectHexMode() => SelectViewMode(PayloadDiffViewMode.Hex);

    public void RequestSwap()
    {
        if (SwapRequested is not null)
        {
            SwapRequested.Invoke();
            return;
        }

        if (LeftInput is not null && RightInput is not null)
        {
            var oldLeft = LeftInput;
            var oldRight = RightInput;
            SetInputs(oldRight, oldLeft, IsBaselinePinned);
        }
    }

    public void RequestUnpinBaseline() => UnpinBaselineRequested?.Invoke();

    public void RequestClose() => CloseRequested?.Invoke();

    public void AddIgnoredFieldFromInput()
    {
        if (string.IsNullOrWhiteSpace(NewIgnoredFieldText))
        {
            return;
        }

        var parts = NewIgnoredFieldText.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            PayloadDiffPreferences.AddIgnoredField(part);
        }

        NewIgnoredFieldText = string.Empty;
    }

    public void IgnoreField(string? fieldName)
    {
        if (!string.IsNullOrWhiteSpace(fieldName))
        {
            PayloadDiffPreferences.AddIgnoredField(fieldName);
        }
    }

    public void RemoveIgnoredField(string? fieldName)
    {
        if (!string.IsNullOrWhiteSpace(fieldName))
        {
            PayloadDiffPreferences.RemoveIgnoredField(fieldName);
        }
    }

    public void AddCommonVolatileFields()
    {
        foreach (var field in PayloadDiffPreferences.CommonVolatileFields)
        {
            PayloadDiffPreferences.AddIgnoredField(field);
        }
    }

    public void ClearIgnoredFields() => PayloadDiffPreferences.ClearIgnoredFields();

    public void ExpandCollapsedGroup(int groupId)
    {
        if (_expandedCollapsedGroups.Add(groupId))
        {
            TriggerRecompute();
        }
    }

    public void NavigateNextChange()
    {
        if (TotalChangeCount == 0)
        {
            return;
        }

        CurrentChangeIndex = (CurrentChangeIndex + 1) % TotalChangeCount;
        ApplyActiveHunkHighlight(scrollToActive: true);
    }

    public void NavigatePreviousChange()
    {
        if (TotalChangeCount == 0)
        {
            return;
        }

        CurrentChangeIndex = CurrentChangeIndex <= 0 ? TotalChangeCount - 1 : CurrentChangeIndex - 1;
        ApplyActiveHunkHighlight(scrollToActive: true);
    }

    public string BuildCopyDiffText()
    {
        if (LeftInput is null || RightInput is null || _lastResult is null)
        {
            return string.Empty;
        }

        return PayloadDiffService.FormatDiffForClipboard(LeftInput, RightInput, _lastResult, ViewMode);
    }

    public void RebuildAvailableFormats()
    {
        var previous = SelectedFormatName;
        AvailableFormats.Clear();
        AvailableFormats.Add("Auto");
        AvailableFormats.Add("JSON");
        AvailableFormats.Add("XML");
        AvailableFormats.Add("MessagePack as JSON");
        AvailableFormats.Add("Sparkplug B");
        AvailableFormats.Add("UTF-8");
        AvailableFormats.Add("RAW");

        var decoders = ScriptHookService.Current?.GetEnabledHooks(ScriptHookType.PayloadDecoder);
        if (decoders is not null)
        {
            foreach (var decoder in decoders)
            {
                AvailableFormats.Add($"Script: {decoder.Name}");
            }
        }

        if (!AvailableFormats.Contains(previous))
        {
            SelectedFormatName = "Auto";
        }
    }

    public async Task ComputeNowAsync(CancellationToken cancellationToken = default)
    {
        if (LeftInput is null || RightInput is null)
        {
            ClearResults();
            return;
        }

        CancelPendingCompute();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _computeCts = cts;
        var token = cts.Token;

        IsComputing = true;
        var left = LeftInput;
        var right = RightInput;
        var options = new PayloadDiffOptions(
            FormatName: SelectedFormatName,
            UseBase64PreDecoding: UseBase64PreDecoding,
            SemanticJson: SemanticJsonEnabled,
            CollapseUnchanged: CollapseUnchanged,
            ContextLines: 3,
            IgnoredJsonFields: [.. IgnoredFields],
            ExpandedCollapsedGroups: _expandedCollapsedGroups.Count > 0 ? new HashSet<int>(_expandedCollapsedGroups) : null);

        try
        {
            var result = await PayloadDiffService.ComputeDiffAsync(left, right, options, token);
            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            ApplyResult(result);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer selection/option change.
        }
        finally
        {
            if (ReferenceEquals(_computeCts, cts))
            {
                IsComputing = false;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PayloadDiffPreferences.Unsubscribe(this);
        CancelPendingCompute();
    }

    internal void NotifySharedIgnoredFieldsChanged()
    {
        if (_disposed)
        {
            return;
        }

        SyncIgnoredFieldsFromPreferences();
        if (HasBothInputs && IsJsonAvailable)
        {
            TriggerRecompute();
        }
    }

    void TriggerRecompute()
    {
        if (_disposed)
        {
            return;
        }

        _ = ComputeNowAsync();
    }

    void ApplyResult(PayloadDiffResult result)
    {
        _lastResult = result;
        DecodeWarning = result.DecodeWarning;

        UnifiedLines.Clear();
        foreach (var line in result.UnifiedLines)
        {
            UnifiedLines.Add(new UnifiedDiffLineViewModel(line));
        }

        SideBySideRows.Clear();
        foreach (var row in result.SideBySideRows)
        {
            SideBySideRows.Add(new SideBySideDiffRowViewModel(row));
        }

        JsonChanges.Clear();
        foreach (var change in result.JsonChanges)
        {
            JsonChanges.Add(new JsonDiffEntryViewModel(change));
        }

        HexRows.Clear();
        foreach (var hexRow in result.HexRows)
        {
            HexRows.Add(new HexDiffRowViewModel(hexRow));
        }

        // Smart default view selection when the user has not explicitly pinned a view mode,
        // or when the previously selected view mode is incompatible with the current payload type.
        if (result.Summary.IsBinary)
        {
            ViewMode = PayloadDiffViewMode.Hex;
        }
        else if (!_hasExplicitUserMode)
        {
            ViewMode = result.Summary.IsJson
                ? PayloadDiffViewMode.SemanticJson
                : PayloadDiffViewMode.SideBySide;
        }
        else if (ViewMode == PayloadDiffViewMode.SemanticJson && !result.Summary.IsJson)
        {
            ViewMode = PayloadDiffViewMode.SideBySide;
        }

        NotifySummaryChanged();
        NotifyViewModeChanged();
        RefreshNavigationCountAndHighlight(scrollToActive: false);
    }

    void ClearResults()
    {
        _lastResult = null;
        DecodeWarning = null;
        UnifiedLines.Clear();
        SideBySideRows.Clear();
        JsonChanges.Clear();
        HexRows.Clear();
        CurrentChangeIndex = -1;
        TotalChangeCount = 0;
        NotifySummaryChanged();
        NotifyViewModeChanged();
    }

    void RefreshNavigationCountAndHighlight(bool scrollToActive)
    {
        if (_lastResult is null)
        {
            TotalChangeCount = 0;
            CurrentChangeIndex = -1;
            return;
        }

        var count = ViewMode switch
        {
            PayloadDiffViewMode.SemanticJson when _lastResult.Summary.IsJson => JsonChanges.Count,
            PayloadDiffViewMode.Hex => _lastResult.Summary.HexHunkCount,
            _ when _lastResult.Summary.IsBinary => _lastResult.Summary.HexHunkCount,
            _ => _lastResult.Summary.TextHunkCount
        };

        TotalChangeCount = count;
        CurrentChangeIndex = count > 0 ? 0 : -1;
        ApplyActiveHunkHighlight(scrollToActive);
    }

    void ApplyActiveHunkHighlight(bool scrollToActive)
    {
        var active = CurrentChangeIndex;
        var targetRowIndex = -1;

        for (var i = 0; i < JsonChanges.Count; i++)
        {
            var match = active >= 0 && JsonChanges[i].HunkIndex == active;
            JsonChanges[i].IsActiveHunk = match;
            if (match && ViewMode == PayloadDiffViewMode.SemanticJson && targetRowIndex < 0)
            {
                targetRowIndex = i;
            }
        }

        for (var i = 0; i < SideBySideRows.Count; i++)
        {
            var match = active >= 0 && SideBySideRows[i].HunkIndex == active;
            SideBySideRows[i].IsActiveHunk = match;
            if (match && ViewMode == PayloadDiffViewMode.SideBySide && targetRowIndex < 0)
            {
                targetRowIndex = i;
            }
        }

        for (var i = 0; i < UnifiedLines.Count; i++)
        {
            var match = active >= 0 && UnifiedLines[i].HunkIndex == active;
            UnifiedLines[i].IsActiveHunk = match;
            if (match && ViewMode == PayloadDiffViewMode.Unified && targetRowIndex < 0)
            {
                targetRowIndex = i;
            }
        }

        for (var i = 0; i < HexRows.Count; i++)
        {
            var match = active >= 0 && HexRows[i].HunkIndex == active;
            HexRows[i].IsActiveHunk = match;
            if (match && (ViewMode == PayloadDiffViewMode.Hex || IsBinaryPayload) && targetRowIndex < 0)
            {
                targetRowIndex = i;
            }
        }

        if (scrollToActive && targetRowIndex >= 0)
        {
            ScrollToRowRequested?.Invoke(ViewMode, targetRowIndex);
        }
    }

    void SyncIgnoredFieldsFromPreferences()
    {
        var current = PayloadDiffPreferences.GetIgnoredFields();
        IgnoredFields.Clear();
        foreach (var field in current)
        {
            IgnoredFields.Add(field);
        }

        this.RaisePropertyChanged(nameof(HasIgnoredFields));
    }

    void CancelPendingCompute()
    {
        if (_computeCts is null)
        {
            return;
        }

        _computeCts.Cancel();
        _computeCts.Dispose();
        _computeCts = null;
    }

    void NotifyInputsChanged()
    {
        this.RaisePropertyChanged(nameof(HasBothInputs));
        this.RaisePropertyChanged(nameof(LeftHeaderTitle));
        this.RaisePropertyChanged(nameof(LeftHeaderTimestamp));
        this.RaisePropertyChanged(nameof(RightHeaderTitle));
        this.RaisePropertyChanged(nameof(RightHeaderTimestamp));
        NotifyViewModeChanged();
    }

    void NotifyViewModeChanged()
    {
        this.RaisePropertyChanged(nameof(IsSemanticJsonMode));
        this.RaisePropertyChanged(nameof(IsSideBySideMode));
        this.RaisePropertyChanged(nameof(IsUnifiedMode));
        this.RaisePropertyChanged(nameof(IsHexMode));
        this.RaisePropertyChanged(nameof(ShowJsonChangesView));
        this.RaisePropertyChanged(nameof(ShowSideBySideView));
        this.RaisePropertyChanged(nameof(ShowUnifiedView));
        this.RaisePropertyChanged(nameof(ShowHexView));
        this.RaisePropertyChanged(nameof(ShowIgnoredFieldsBar));
    }

    void NotifySummaryChanged()
    {
        this.RaisePropertyChanged(nameof(IsJsonAvailable));
        this.RaisePropertyChanged(nameof(IsBinaryPayload));
        this.RaisePropertyChanged(nameof(IsIdentical));
        this.RaisePropertyChanged(nameof(HasDifferences));
        this.RaisePropertyChanged(nameof(SummaryPrimaryBadgeText));
        this.RaisePropertyChanged(nameof(IgnoredCountBadgeText));
        this.RaisePropertyChanged(nameof(HasIgnoredMatches));
        this.RaisePropertyChanged(nameof(DetectedFormatBadgeText));
        this.RaisePropertyChanged(nameof(HasDetectedFormatBadge));
        this.RaisePropertyChanged(nameof(ShowIgnoredFieldsBar));
    }
}
