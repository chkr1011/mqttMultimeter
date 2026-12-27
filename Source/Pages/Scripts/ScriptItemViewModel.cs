using System.Globalization;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Scripting;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptItemViewModel : BaseViewModel
{
    const int MaxConsoleLines = 250;

    readonly Queue<string> _consoleLines = new();
    CancellationTokenSource? _runCts;

    public ScriptItemViewModel(ScriptsPageViewModel ownerPage, Guid? id = null)
    {
        OwnerPage = ownerPage ?? throw new ArgumentNullException(nameof(ownerPage));
        Id = id is { } existing && existing != Guid.Empty ? existing : Guid.NewGuid();
        RebuildReferenceItems();
    }

    public event EventHandler? DefinitionChanged;

    public Guid Id { get; }

    public ScriptsPageViewModel OwnerPage { get; }

    public IReadOnlyList<ScriptHookTypeOption> HookTypeOptions => ScriptHookTypeOption.All;

    public string Name
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                this.RaiseAndSetIfChanged(ref field, value);
                RaiseDefinitionChanged();
            }
        }
    } = "Untitled";

    public string Code
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                this.RaiseAndSetIfChanged(ref field, value);
                RaiseDefinitionChanged();
            }
        }
    } = string.Empty;

    public ScriptHookType HookType
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SelectedHookType));
            this.RaisePropertyChanged(nameof(IsWorkflow));
            this.RaisePropertyChanged(nameof(IsHook));
            this.RaisePropertyChanged(nameof(IsAutoResponder));
            this.RaisePropertyChanged(nameof(BadgeText));
            this.RaisePropertyChanged(nameof(HookHintText));
            this.RaisePropertyChanged(nameof(ModeOverviewMarkdown));
            this.RaisePropertyChanged(nameof(PrimaryActionText));
            this.RaisePropertyChanged(nameof(SubtitleText));
            RebuildReferenceItems();
            RaiseDefinitionChanged();
        }
    }

    public ScriptHookTypeOption SelectedHookType
    {
        get => ScriptHookTypeOption.FromValue(HookType);
        set
        {
            if (value is not null)
            {
                HookType = value.Value;
            }
        }
    }

    public bool IsEnabled
    {
        get;
        set
        {
            if (field != value)
            {
                this.RaiseAndSetIfChanged(ref field, value);
                RaiseDefinitionChanged();
            }
        }
    }

    public string TopicFilter
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                this.RaiseAndSetIfChanged(ref field, value);
                this.RaisePropertyChanged(nameof(SubtitleText));
                RaiseDefinitionChanged();
            }
        }
    } = string.Empty;

    public bool IsWorkflow => HookType == ScriptHookType.Workflow;

    public bool IsHook => HookType != ScriptHookType.Workflow;

    public bool IsAutoResponder => HookType == ScriptHookType.AutoResponder;

    public string BadgeText => SelectedHookType.BadgeText;

    public string HookHintText => SelectedHookType.HintText;

    public string PrimaryActionText => IsWorkflow ? "Run" : "Test Hook";

    public string SubtitleText =>
        IsWorkflow
            ? "Manual client workflow"
            : (string.IsNullOrWhiteSpace(TopicFilter) ? "# (all topics)" : TopicFilter.Trim());

    public bool IsRunning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanRun));
        }
    }

    public bool CanRun => !IsRunning;

    public string ConsoleOutput
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string LastExecutionStatusText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string LastExecutionDurationText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool HasExecutionStatus => !string.IsNullOrEmpty(LastExecutionStatusText);

    public bool IsLastExecutionSuccess
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsLastExecutionError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ScriptDefinition ToDefinition()
    {
        return new ScriptDefinition(
            Id,
            Name,
            Code,
            HookType,
            IsHook && IsEnabled,
            TopicFilter);
    }

    public void ClearConsole()
    {
        _consoleLines.Clear();
        ConsoleOutput = string.Empty;
        TestPreviewOutput = string.Empty;
        SetExecutionBadge(string.Empty, null, isSuccess: false, isError: false);
    }

    public void Stop()
    {
        _runCts?.Cancel();
    }

    public async Task RunOrTestAsync()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        _runCts?.Dispose();
        _runCts = new CancellationTokenSource();
        var token = _runCts.Token;

        TestPreviewOutput = string.Empty;
        SetExecutionBadge("Running...", null, isSuccess: false, isError: false);

        try
        {
            if (IsWorkflow)
            {
                SelectedOutputTabIndex = 0;
                AppendConsoleLine($"--- Running workflow '{Name}' ---");

                var result = await OwnerPage.ExecuteWorkflowAsync(Code, PostConsoleLineFromWorker, token);
                if (result.IsSuccess)
                {
                    if (!string.IsNullOrEmpty(result.FormattedReturnValue))
                    {
                        AppendConsoleLine($"[RESULT] {result.FormattedReturnValue}");
                        TestPreviewOutput = result.FormattedReturnValue;
                    }

                    AppendConsoleLine($"--- Completed in {FormatDuration(result.Duration)} ---");
                    SetExecutionBadge("Success", result.Duration, isSuccess: true, isError: false);
                }
                else if (result.IsCanceled)
                {
                    SetExecutionBadge("Canceled", result.Duration, isSuccess: false, isError: false);
                }
                else
                {
                    TestPreviewOutput = result.ErrorMessage ?? "Execution failed.";
                    SetExecutionBadge("Error", result.Duration, isSuccess: false, isError: true);
                }
            }
            else
            {
                await RunHookSandboxTestAsync(token);
            }
        }
        catch (Exception ex)
        {
            AppendConsoleLine($"[ERROR] {ex.Message}");
            TestPreviewOutput = ex.Message;
            SetExecutionBadge("Error", null, isSuccess: false, isError: true);
        }
        finally
        {
            IsRunning = false;
            _runCts?.Dispose();
            _runCts = null;
        }
    }

    public void AppendHookExecution(ScriptHookExecutedEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);

        foreach (var log in args.Logs)
        {
            AppendConsoleLine(log);
        }

        if (!string.IsNullOrEmpty(args.Summary))
        {
            AppendConsoleLine($"[{DateTime.Now:HH:mm:ss.fff}] [HOOK] {args.Summary} ({FormatDuration(args.Duration)})");
        }

        SetExecutionBadge(
            args.IsSuccess ? "Success" : "Error",
            args.Duration,
            isSuccess: args.IsSuccess,
            isError: !args.IsSuccess);
    }

    void PostConsoleLineFromWorker(string line)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() => AppendConsoleLine(line));
    }

    void AppendConsoleLine(string line)
    {
        _consoleLines.Enqueue(line);
        while (_consoleLines.Count > MaxConsoleLines)
        {
            _consoleLines.Dequeue();
        }

        ConsoleOutput = string.Join(Environment.NewLine, _consoleLines);
    }

    void SetExecutionBadge(string status, TimeSpan? duration, bool isSuccess, bool isError)
    {
        LastExecutionStatusText = status;
        LastExecutionDurationText = duration.HasValue ? FormatDuration(duration.Value) : string.Empty;
        IsLastExecutionSuccess = isSuccess;
        IsLastExecutionError = isError;
        this.RaisePropertyChanged(nameof(HasExecutionStatus));
    }

    void RaiseDefinitionChanged()
    {
        DefinitionChanged?.Invoke(this, EventArgs.Empty);
    }

    static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalMilliseconds < 1000
            ? string.Create(CultureInfo.InvariantCulture, $"{duration.TotalMilliseconds:0.0} ms")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.00} s");
    }
}
