using System.Collections.Specialized;
using System.ComponentModel;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Subscriptions.State;
using mqttMultimeter.Services.Mqtt;
using mqttMultimeter.Services.State;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed class SubscriptionsPageViewModel : BasePageViewModel
{
    readonly IMqttClientService _mqttClientService;
    readonly HashSet<SubscriptionItemViewModel> _trackedItems = [];

    public SubscriptionsPageViewModel(IMqttClientService mqttClientService, IStateService stateService)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));

        ArgumentNullException.ThrowIfNull(stateService);

        Items.Collection.CollectionChanged += OnSubscriptionsCollectionChanged;

        stateService.Saving += SaveState;
        LoadState(stateService);
    }

    public event EventHandler? SubscriptionTagsChanged;

    public PageItemsViewModel<SubscriptionItemViewModel> Items { get; } = new();

    public IReadOnlyList<SubscriptionTagRule> GetColorTagRules()
    {
        var rules = new List<SubscriptionTagRule>();

        foreach (var item in Items.Collection)
        {
            if (string.IsNullOrWhiteSpace(item.Topic) || string.IsNullOrWhiteSpace(item.ColorTag))
            {
                continue;
            }

            var topicFilter = item.Topic.Trim();
            rules.Add(new SubscriptionTagRule(
                string.IsNullOrWhiteSpace(item.Name) ? topicFilter : item.Name.Trim(),
                topicFilter,
                item.ColorTag,
                SubscriptionColorPalette.ComputeTopicFilterSpecificity(topicFilter)));
        }

        rules.Sort(static (a, b) => b.SpecificityScore.CompareTo(a.SpecificityScore));
        return rules;
    }

    public void AddItem()
    {
        var newItem = new SubscriptionItemViewModel(this)
        {
            Name = "Untitled"
        };

        newItem.UserProperties.AddEmptyItem();

        Items.Collection.Add(newItem);
    }

    public async Task SubscribeItem(SubscriptionItemViewModel item)
    {
        try
        {
            await Task.Yield();
            var response = await _mqttClientService.Subscribe(item);
            item.Response.ApplyResponse(response);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }

    public async Task UnsubscribeItem(SubscriptionItemViewModel item)
    {
        try
        {
            var response = await _mqttClientService.Unsubscribe(item);
            item.Response.ApplyResponse(response);
        }
        catch (Exception exception)
        {
            App.ShowException(exception);
        }
    }

    void OnSubscriptionsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var item in _trackedItems)
            {
                item.PropertyChanged -= OnSubscriptionItemPropertyChanged;
            }

            _trackedItems.Clear();

            foreach (var item in Items.Collection)
            {
                TrackItem(item);
            }
        }
        else
        {
            if (e.OldItems is not null)
            {
                foreach (SubscriptionItemViewModel item in e.OldItems)
                {
                    UntrackItem(item);
                }
            }

            if (e.NewItems is not null)
            {
                foreach (SubscriptionItemViewModel item in e.NewItems)
                {
                    TrackItem(item);
                }
            }
        }

        SubscriptionTagsChanged?.Invoke(this, EventArgs.Empty);
    }

    void TrackItem(SubscriptionItemViewModel item)
    {
        if (_trackedItems.Add(item))
        {
            item.PropertyChanged += OnSubscriptionItemPropertyChanged;
        }
    }

    void UntrackItem(SubscriptionItemViewModel item)
    {
        if (_trackedItems.Remove(item))
        {
            item.PropertyChanged -= OnSubscriptionItemPropertyChanged;
        }
    }

    void OnSubscriptionItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SubscriptionItemViewModel.ColorTag)
            or nameof(SubscriptionItemViewModel.Topic)
            or nameof(SubscriptionItemViewModel.Name))
        {
            SubscriptionTagsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    void LoadState(IStateService stateService)
    {
        stateService.TryGet(SubscriptionsPageState.Key, out SubscriptionsPageState? state);
        SubscriptionsPageStateLoader.Apply(this, state);

        Items.SelectedItem = Items.Collection.FirstOrDefault();
    }

    void SaveState(object? sender, SavingStateEventArgs eventArgs)
    {
        var state = SubscriptionsPageStateFactory.Create(this);
        eventArgs.StateService.Set(SubscriptionsPageState.Key, state);
    }
}
