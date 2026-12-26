using System.Collections.Specialized;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Scripts.Completion;
using mqttMultimeter.Pages.Scripts.State;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.State;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

namespace mqttMultimeter.Pages.Scripts;

public sealed class ScriptsPageViewModel : BasePageViewModel
{
    readonly IScriptEngineService _engineService;
    readonly IScriptHookService _hookService;
    readonly IScriptSessionStore _sessionStore;
    readonly IScriptClientAdapter _clientAdapter;

    bool _isSuppressingHookSync;

    public ScriptsPageViewModel(
        IScriptEngineService engineService,
        IScriptHookService hookService,
        IScriptSessionStore sessionStore,
        IScriptClientAdapter clientAdapter,
        IStateService stateService)
    {
        _engineService = engineService ?? throw new ArgumentNullException(nameof(engineService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
        _clientAdapter = clientAdapter ?? throw new ArgumentNullException(nameof(clientAdapter));
        ArgumentNullException.ThrowIfNull(stateService);

        Items.Collection.CollectionChanged += OnCollectionChanged;
        _sessionStore.Changed += OnSessionStoreChanged;
        _hookService.HookExecuted += OnHookExecuted;

        stateService.Saving += SaveState;
        LoadState(stateService);
        UpdateSessionStoreBadge();

        this.WhenAnyValue(x => x.Items.SelectedItem)
            .Subscribe(selected => selected?.RefreshReferenceItems());
    }

    public PageItemsViewModel<ScriptItemViewModel> Items { get; } = new();

    public IReadOnlyList<ScriptTemplate> Templates => ScriptTemplateLibrary.All;

    public int SessionStoreCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SessionStoreBadgeText));
        }
    }

    public string SessionStoreBadgeText =>
        SessionStoreCount == 1 ? "State: 1 key" : $"State: {SessionStoreCount} keys";

    public void AddItem()
    {
        var newItem = new ScriptItemViewModel(this)
        {
            Name = "Untitled",
            HookType = ScriptHookType.Workflow,
            Code = """
                // Control connections, subscriptions, and publishes via `client`,
                // and share cross-run variables via `state`.
                console.log("Saved connections:", client.connections());
                """
        };

        AttachItem(newItem);
        Items.Collection.Add(newItem);
        Items.SelectedItem = newItem;
    }

    public void AddFromTemplate(ScriptTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var newItem = new ScriptItemViewModel(this)
        {
            Name = template.Name,
            HookType = template.HookType,
            TopicFilter = template.TopicFilter,
            SampleTopic = string.IsNullOrEmpty(template.SampleTopic) ? "sensors/demo/telemetry" : template.SampleTopic,
            SamplePayload = string.IsNullOrEmpty(template.SamplePayload) ? """{"temperature": 21.5}""" : template.SamplePayload,
            SampleIsHex = template.SampleIsHex,
            IsEnabled = false,
            Code = template.Code
        };

        AttachItem(newItem);
        Items.Collection.Add(newItem);
        Items.SelectedItem = newItem;
    }

    public void ClearSessionStore()
    {
        _sessionStore.Clear();
    }

    public ScriptCompletionContext GetCompletionContext()
    {
        return new ScriptCompletionContext
        {
            ConnectionNames = _clientAdapter.GetConnectionNames(),
            PublishItemNames = _clientAdapter.GetPublishItemNames(),
            SubscriptionItemNames = _clientAdapter.GetSubscriptionItemNames(),
            StateKeys = _sessionStore.Keys()
        };
    }

    internal void RegisterLoadedItem(ScriptItemViewModel item)
    {
        AttachItem(item);
        Items.Collection.Add(item);
    }

    internal Task<ScriptExecutionResult> ExecuteWorkflowAsync(
        string code,
        Action<string> onLogLine,
        CancellationToken cancellationToken)
    {
        return _engineService.ExecuteWorkflowAsync(code, _clientAdapter, onLogLine, cancellationToken);
    }

    internal ScriptDecodeResult TestDecodePayload(
        string code,
        ScriptMqttMessage sampleMessage,
        Action<string> onLogLine)
    {
        return _engineService.DecodePayload(code, sampleMessage, onLogLine);
    }

    internal ScriptPreProcessResult TestPreProcessPublish(
        string code,
        ScriptMqttMessage sampleMessage,
        Action<string> onLogLine)
    {
        return _engineService.PreProcessPublish(code, sampleMessage, onLogLine);
    }

    internal Task<ScriptAutoResponderResult> TestAutoResponderAsync(
        string code,
        ScriptMqttMessage sampleMessage,
        IScriptClientAdapter sandboxAdapter,
        Action<string> onLogLine,
        CancellationToken cancellationToken)
    {
        return _engineService.ExecuteAutoResponderAsync(code, sampleMessage, sandboxAdapter, onLogLine, cancellationToken);
    }

    void AttachItem(ScriptItemViewModel item)
    {
        item.DefinitionChanged += OnItemDefinitionChanged;
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (ScriptItemViewModel oldItem in e.OldItems)
            {
                oldItem.DefinitionChanged -= OnItemDefinitionChanged;
                oldItem.Stop();
            }
        }

        SyncHookDefinitions();
    }

    void OnItemDefinitionChanged(object? sender, EventArgs e)
    {
        SyncHookDefinitions();
    }

    void SyncHookDefinitions()
    {
        if (_isSuppressingHookSync)
        {
            return;
        }

        var definitions = Items.Collection.Select(i => i.ToDefinition()).ToArray();
        _hookService.UpdateDefinitions(definitions);
    }

    void OnSessionStoreChanged(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(UpdateSessionStoreBadge);
    }

    void UpdateSessionStoreBadge()
    {
        SessionStoreCount = _sessionStore.Count;
    }

    void OnHookExecuted(object? sender, ScriptHookExecutedEventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            var matchingItem = Items.Collection.FirstOrDefault(i => i.Id == e.ScriptId);
            matchingItem?.AppendHookExecution(e);
        });
    }

    void LoadState(IStateService stateService)
    {
        _isSuppressingHookSync = true;
        try
        {
            stateService.TryGet(ScriptsPageState.Key, out ScriptsPageState? state);
            ScriptsPageStateLoader.Apply(this, state);
            Items.SelectedItem = Items.Collection.FirstOrDefault();
        }
        finally
        {
            _isSuppressingHookSync = false;
        }

        SyncHookDefinitions();
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        var state = ScriptsPageStateFactory.Create(this);
        eventArgs.StateService.Set(ScriptsPageState.Key, state);
    }
}
