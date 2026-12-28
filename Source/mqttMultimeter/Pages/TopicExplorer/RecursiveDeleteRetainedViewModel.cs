using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using MQTTnet;
using MQTTnet.Protocol;
using ReactiveUI;

namespace mqttMultimeter.Pages.TopicExplorer;

public sealed record RetainedTopicCandidate(
    TopicExplorerTreeNodeViewModel Node,
    string Topic,
    string PayloadPreview,
    DateTime LastUpdated,
    string RelativeAge,
    MqttQualityOfServiceLevel QualityOfServiceLevel,
    MqttApplicationMessage? ApplicationMessage);

public sealed class RecursiveDeleteRetainedViewModel : BaseViewModel
{
    readonly IReadOnlyList<RetainedTopicCandidate> _allCandidates;
    readonly Func<RetainedTopicCandidate, CancellationToken, Task> _deleteTopicAsync;
    readonly Action<TopicExplorerTreeNodeViewModel> _onNodeCleared;

    CancellationTokenSource? _deleteCts;

    public RecursiveDeleteRetainedViewModel(
        string branchDisplay,
        IReadOnlyList<RetainedTopicCandidate> candidates,
        Func<RetainedTopicCandidate, CancellationToken, Task> deleteTopicAsync,
        Action<TopicExplorerTreeNodeViewModel> onNodeCleared)
    {
        BranchDisplay = branchDisplay ?? "#";
        _allCandidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _deleteTopicAsync = deleteTopicAsync ?? throw new ArgumentNullException(nameof(deleteTopicAsync));
        _onNodeCleared = onNodeCleared ?? throw new ArgumentNullException(nameof(onNodeCleared));

        RebuildFilteredCandidates();
    }

    public event EventHandler? CloseRequested;

    public string BranchDisplay { get; }

    public int TotalCandidatesCount => _allCandidates.Count;

    public ObservableCollection<RetainedTopicCandidate> FilteredCandidates { get; } = [];

    public int AffectedCount => FilteredCandidates.Count;

    public bool CanDelete => !IsDeleting && AffectedCount > 0;

    public bool CanExportBackup => !IsDeleting && AffectedCount > 0;

    public int SelectedAgeFilterIndex
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            RebuildFilteredCandidates();
        }
    }

    public bool IsDeleting
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanDelete));
            this.RaisePropertyChanged(nameof(CanExportBackup));
            this.RaisePropertyChanged(nameof(CancelButtonText));
        }
    }

    public int DeletedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int FailedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int TotalToDelete
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double ProgressPercentage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ProgressText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string? BackupStatusText
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasBackupStatus));
        }
    }

    public bool HasBackupStatus => !string.IsNullOrEmpty(BackupStatusText);

    public string? ErrorText
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    public string SummaryText =>
        AffectedCount == TotalCandidatesCount
            ? $"{AffectedCount:N0} retained {(AffectedCount == 1 ? "topic" : "topics")} will be cleared by publishing an empty payload with Retain = true."
            : $"{AffectedCount:N0} of {TotalCandidatesCount:N0} retained topics match the selected age filter.";

    public string DeleteButtonText =>
        AffectedCount == 1
            ? "Delete 1 Retained Message"
            : $"Delete {AffectedCount:N0} Retained Messages";

    public string CancelButtonText => IsDeleting ? "Stop Deletion" : "Cancel";

    public async Task ExportBackupAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        ErrorText = null;
        var exportItems = new List<(MqttApplicationMessage Message, DateTime Timestamp)>(FilteredCandidates.Count);

        foreach (var candidate in FilteredCandidates)
        {
            var message = candidate.ApplicationMessage ?? new MqttApplicationMessageBuilder()
                .WithTopic(candidate.Topic)
                .WithQualityOfServiceLevel(candidate.QualityOfServiceLevel)
                .WithRetainFlag(true)
                .Build();

            exportItems.Add((message, candidate.LastUpdated));
        }

        await RetainedBackupExportService.ExportAsync(exportItems, filePath, cancellationToken).ConfigureAwait(true);

        var fileName = Path.GetFileName(filePath);
        BackupStatusText = $"Backup saved ({exportItems.Count:N0} {(exportItems.Count == 1 ? "topic" : "topics")}): {fileName}";
    }

    public async Task ExecuteDeleteAsync()
    {
        if (!CanDelete)
        {
            return;
        }

        ErrorText = null;
        IsDeleting = true;
        DeletedCount = 0;
        FailedCount = 0;

        var targets = FilteredCandidates.ToList();
        TotalToDelete = targets.Count;
        ProgressPercentage = 0;
        ProgressText = $"Deleting 0 / {TotalToDelete:N0}...";

        _deleteCts?.Dispose();
        _deleteCts = new CancellationTokenSource();
        var token = _deleteCts.Token;

        try
        {
            for (var i = 0; i < targets.Count; i++)
            {
                token.ThrowIfCancellationRequested();

                var candidate = targets[i];
                try
                {
                    await _deleteTopicAsync(candidate, token).ConfigureAwait(true);
                    _onNodeCleared(candidate.Node);
                    DeletedCount++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    FailedCount++;
                    ErrorText = $"Failed to delete '{candidate.Topic}': {exception.Message}";
                }

                var processed = i + 1;
                ProgressPercentage = TotalToDelete > 0 ? processed * 100.0 / TotalToDelete : 100.0;
                ProgressText = $"Deleting {processed:N0} / {TotalToDelete:N0}...";
            }

            if (FailedCount == 0)
            {
                CloseRequested?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ProgressText = $"Completed with {FailedCount:N0} failure(s). Deleted {DeletedCount:N0} / {TotalToDelete:N0}.";
                RebuildFilteredCandidates();
            }
        }
        catch (OperationCanceledException)
        {
            ProgressText = $"Cancelled after deleting {DeletedCount:N0} / {TotalToDelete:N0} retained messages.";
            RebuildFilteredCandidates();
        }
        finally
        {
            IsDeleting = false;
            _deleteCts?.Dispose();
            _deleteCts = null;
        }
    }

    public void Cancel()
    {
        if (IsDeleting)
        {
            _deleteCts?.Cancel();
            return;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    void RebuildFilteredCandidates()
    {
        var now = DateTime.Now;
        var minAge = SelectedAgeFilterIndex switch
        {
            1 => TimeSpan.FromMinutes(5),
            2 => TimeSpan.FromHours(1),
            3 => TimeSpan.FromHours(24),
            4 => TimeSpan.FromDays(7),
            _ => TimeSpan.Zero
        };

        FilteredCandidates.Clear();

        foreach (var candidate in _allCandidates)
        {
            if (!candidate.Node.Item.IsRetained)
            {
                continue;
            }

            if (minAge > TimeSpan.Zero && (now - candidate.LastUpdated) < minAge)
            {
                continue;
            }

            FilteredCandidates.Add(candidate);
        }

        this.RaisePropertyChanged(nameof(AffectedCount));
        this.RaisePropertyChanged(nameof(CanDelete));
        this.RaisePropertyChanged(nameof(CanExportBackup));
        this.RaisePropertyChanged(nameof(SummaryText));
        this.RaisePropertyChanged(nameof(DeleteButtonText));
    }
}
