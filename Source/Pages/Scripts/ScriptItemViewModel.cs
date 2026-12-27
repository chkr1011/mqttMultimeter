using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Scripts.Completion;
using mqttMultimeter.Pages.Scripts.Reference;
using mqttMultimeter.Services.Scripting;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Scripts;

public sealed class ScriptItemViewModel : BaseViewModel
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

    public event Action<string>? InsertSnippetRequested;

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

    public string ModeOverviewMarkdown => ScriptApiCatalog.GetModeOverviewMarkdown(HookType);

    public bool IsReferenceVisible
    {
        get;
        set
        {
            if (field != value)
            {
                this.RaiseAndSetIfChanged(ref field, value);
                if (value)
                {
                    RebuildReferenceItems();
                }
            }
        }
    } = true;

    public string ReferenceFilterText
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                this.RaiseAndSetIfChanged(ref field, value);
                RebuildReferenceItems();
            }
        }
    } = string.Empty;

    public ObservableCollection<ScriptReferenceItemViewModel> ReferenceItems { get; } = [];

    public ObservableCollection<ScriptReferenceItemViewModel> SavedProfileItems { get; } = [];

    public bool HasSavedProfileItems => SavedProfileItems.Count > 0;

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

    public string TestPreviewOutput
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int SelectedOutputTabIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SampleTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "sensors/demo/telemetry";

    public string SamplePayload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = """{"temperature": 21.5}""";

    public bool SampleIsHex
    {
        get;
        set
        {
            if (field != value)
            {
                this.RaiseAndSetIfChanged(ref field, value);
                this.RaisePropertyChanged(nameof(SampleIsText));
            }
        }
    }

    public bool SampleIsText
    {
        get => !SampleIsHex;
        set
        {
            if (value)
            {
                SampleIsHex = false;
            }
        }
    }

    public string SampleResponseTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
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

    async Task RunHookSandboxTestAsync(CancellationToken cancellationToken)
    {
        ScriptMqttMessage sampleMessage;
        try
        {
            sampleMessage = BuildSampleMessage();
        }
        catch (Exception parseEx)
        {
            var err = $"Invalid sample input: {parseEx.Message}";
            AppendConsoleLine($"[ERROR] {err}");
            TestPreviewOutput = err;
            SelectedOutputTabIndex = 1;
            SetExecutionBadge("Error", null, isSuccess: false, isError: true);
            return;
        }

        AppendConsoleLine($"--- Testing {SelectedHookType.DisplayName} on '{sampleMessage.Topic}' ({sampleMessage.PayloadBytes.Length} bytes) ---");

        switch (HookType)
        {
            case ScriptHookType.PayloadDecoder:
            {
                var res = OwnerPage.TestDecodePayload(Code, sampleMessage, PostConsoleLineFromWorker);
                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Decoder failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else if (!res.Handled)
                {
                    TestPreviewOutput = "(Script returned null/undefined — payload passes through to built-in format detection)";
                    SetExecutionBadge("Pass-Through", res.Duration, isSuccess: true, isError: false);
                }
                else
                {
                    TestPreviewOutput = res.FormattedText ?? string.Empty;
                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }

            case ScriptHookType.PublishPreProcessor:
            {
                var res = OwnerPage.TestPreProcessPublish(Code, sampleMessage, PostConsoleLineFromWorker);
                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Pre-processor failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else if (res.IsCanceled)
                {
                    TestPreviewOutput = "(Publish was canceled by pre-processor script)";
                    SetExecutionBadge("Canceled", res.Duration, isSuccess: true, isError: false);
                }
                else
                {
                    var previewObj = new
                    {
                        topic = res.Message.Topic,
                        qos = res.Message.Qos,
                        retain = res.Message.Retain,
                        contentType = res.Message.ContentType,
                        responseTopic = res.Message.ResponseTopic,
                        userProperties = res.Message.UserProperties,
                        payload = ParseJsonOrKeepString(res.Message.Payload),
                        payloadHex = res.Message.Hex
                    };
                    TestPreviewOutput = JsonSerializer.Serialize(previewObj, JsClrValueConverter.IndentedJsonOptions);
                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }

            case ScriptHookType.AutoResponder:
            {
                var sandboxAdapter = new SandboxCaptureClientAdapter();
                var res = await OwnerPage.TestAutoResponderAsync(
                    Code,
                    sampleMessage,
                    sandboxAdapter,
                    PostConsoleLineFromWorker,
                    cancellationToken);

                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Auto-responder failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else
                {
                    var allReplies = sandboxAdapter.CapturedPublishes.Concat(res.Replies).ToList();
                    if (allReplies.Count == 0)
                    {
                        TestPreviewOutput = "(No reply messages generated for this sample input)";
                    }
                    else
                    {
                        var formattedReplies = allReplies.Select(r => new
                        {
                            topic = r.Topic,
                            qos = r.Qos,
                            retain = r.Retain,
                            contentType = r.ContentType,
                            correlationData = r.CorrelationData is { Length: > 0 } ? Encoding.UTF8.GetString(r.CorrelationData) : null,
                            userProperties = r.UserProperties,
                            payload = ParseJsonOrKeepString(Encoding.UTF8.GetString(r.PayloadBytes))
                        });
                        TestPreviewOutput = JsonSerializer.Serialize(formattedReplies, JsClrValueConverter.IndentedJsonOptions);
                    }

                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }
        }
    }

    ScriptMqttMessage BuildSampleMessage()
    {
        byte[] bytes;
        if (SampleIsHex)
        {
            var cleaned = new StringBuilder(SamplePayload.Length);
            foreach (var ch in SamplePayload)
            {
                if (!char.IsWhiteSpace(ch) && ch != '-' && ch != ':')
                {
                    cleaned.Append(ch);
                }
            }

            bytes = Convert.FromHexString(cleaned.ToString());
        }
        else
        {
            bytes = Encoding.UTF8.GetBytes(SamplePayload ?? string.Empty);
        }

        return new ScriptMqttMessage
        {
            Topic = string.IsNullOrWhiteSpace(SampleTopic) ? "test/topic" : SampleTopic.Trim(),
            PayloadBytes = bytes,
            ResponseTopic = string.IsNullOrWhiteSpace(SampleResponseTopic) ? null : SampleResponseTopic.Trim()
        };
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

    public void RefreshReferenceItems()
    {
        RebuildReferenceItems();
    }

    public void RequestSnippetInsertion(string snippet)
    {
        if (!string.IsNullOrEmpty(snippet))
        {
            InsertSnippetRequested?.Invoke(snippet);
        }
    }

    void RebuildReferenceItems()
    {
        var filter = ReferenceFilterText?.Trim() ?? string.Empty;

        ReferenceItems.Clear();
        foreach (var entry in ScriptApiCatalog.Entries)
        {
            if (!entry.Supports(HookType))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(filter) &&
                !entry.Signature.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.MemberName.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.Category.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.SummaryMarkdown.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ReferenceItems.Add(new ScriptReferenceItemViewModel(
                entry.Category,
                entry.Badge,
                entry.Signature,
                entry.SummaryMarkdown,
                entry.SnippetToInsert,
                RequestSnippetInsertion));
        }

        SavedProfileItems.Clear();
        if (HookType is ScriptHookType.Workflow or ScriptHookType.AutoResponder)
        {
            var ctx = OwnerPage.GetCompletionContext();
            if (HookType == ScriptHookType.Workflow)
            {
                foreach (var conn in ctx.ConnectionNames.Where(n => !string.IsNullOrWhiteSpace(n)))
                {
                    if (MatchesFilter(conn, "connect", filter))
                    {
                        var escaped = EscapeJsString(conn);
                        SavedProfileItems.Add(new ScriptReferenceItemViewModel(
                            "Saved Profiles",
                            "connection",
                            $"client.connect(\"{conn}\")",
                            $"Connects saved profile **{conn}**.",
                            $"await client.connect(\"{escaped}\");",
                            RequestSnippetInsertion));
                    }
                }
            }

            foreach (var pub in ctx.PublishItemNames.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                if (MatchesFilter(pub, "publishItem", filter))
                {
                    var escaped = EscapeJsString(pub);
                    SavedProfileItems.Add(new ScriptReferenceItemViewModel(
                        "Saved Profiles",
                        "publish",
                        $"client.publishItem(\"{pub}\")",
                        $"Publishes saved template **{pub}**.",
                        $"await client.publishItem(\"{escaped}\");",
                        RequestSnippetInsertion));
                }
            }

            if (HookType == ScriptHookType.Workflow)
            {
                foreach (var sub in ctx.SubscriptionItemNames.Where(n => !string.IsNullOrWhiteSpace(n)))
                {
                    if (MatchesFilter(sub, "subscribeItem", filter))
                    {
                        var escaped = EscapeJsString(sub);
                        SavedProfileItems.Add(new ScriptReferenceItemViewModel(
                            "Saved Profiles",
                            "subscribe",
                            $"client.subscribeItem(\"{sub}\")",
                            $"Subscribes saved template **{sub}**.",
                            $"await client.subscribeItem(\"{escaped}\");",
                            RequestSnippetInsertion));
                    }
                }
            }
        }

        this.RaisePropertyChanged(nameof(HasSavedProfileItems));
    }

    static bool MatchesFilter(string profileName, string commandName, string filter)
    {
        if (string.IsNullOrEmpty(filter))
        {
            return true;
        }

        return profileName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               commandName.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    static string EscapeJsString(string value)
    {
        return value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    void RaiseDefinitionChanged()
    {
        DefinitionChanged?.Invoke(this, EventArgs.Empty);
    }

    static object ParseJsonOrKeepString(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var trimmed = text.AsSpan().Trim();
            if ((trimmed[0] == '{' && trimmed[^1] == '}') || (trimmed[0] == '[' && trimmed[^1] == ']'))
            {
                try
                {
                    var node = JsonNode.Parse(text);
                    if (node is not null)
                    {
                        return node;
                    }
                }
                catch
                {
                    // Fall back to plain string.
                }
            }
        }

        return text;
    }

    static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalMilliseconds < 1000
            ? string.Create(CultureInfo.InvariantCulture, $"{duration.TotalMilliseconds:0.0} ms")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.00} s");
    }

    sealed class SandboxCaptureClientAdapter : IScriptClientAdapter
    {
        public List<ScriptPublishRequest> CapturedPublishes { get; } = [];

        public bool IsConnected => true;

        public string? ActiveConnectionName => "Sandbox";

        public string[] GetConnectionNames() => ["Sandbox"];

        public string[] GetPublishItemNames() => [];

        public string[] GetSubscriptionItemNames() => [];

        public Task<ScriptConnectResult> ConnectAsync(string? connectionName = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScriptConnectResult(true, connectionName ?? "Sandbox", "Success", null));

        public Task DisconnectAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<ScriptPublishResult> PublishAsync(ScriptPublishRequest request, CancellationToken cancellationToken = default)
        {
            CapturedPublishes.Add(request);
            return Task.FromResult(new ScriptPublishResult(true, "Success", null, 1));
        }

        public Task<ScriptPublishResult> PublishItemAsync(string itemName, ScriptPublishOverrides? overrides = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScriptPublishResult(true, "Success", null, 1));

        public Task<ScriptSubscribeResult> SubscribeAsync(string topicFilter, int qos = 0, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScriptSubscribeResult(true, topicFilter, "GrantedQoS0", null));

        public Task<ScriptSubscribeResult> SubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScriptSubscribeResult(true, itemName, "GrantedQoS0", null));

        public Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<ScriptMqttMessage> WaitForMessageAsync(string topicFilter = "#", int timeoutMs = 10000, Func<ScriptMqttMessage, bool>? predicate = null, CancellationToken cancellationToken = default) =>
            Task.FromException<ScriptMqttMessage>(new TimeoutException("waitForMessage is not available in offline hook sandbox mode."));
    }
}
