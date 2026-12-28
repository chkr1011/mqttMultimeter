using Avalonia.Media;
using mqttMultimeter.Common;
using mqttMultimeter.Controls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Subscriptions;

public sealed class SubscriptionItemViewModel(SubscriptionsPageViewModel ownerPage) : BaseViewModel
{
    bool _updatingCustomHex;

    public string? ColorTag
    {
        get;
        set
        {
            var normalized = SubscriptionColorPalette.TryNormalizeHexColor(value, out var parsed)
                ? parsed
                : null;

            if (string.Equals(field, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, normalized);
            this.RaisePropertyChanged(nameof(HasColorTag));
            this.RaisePropertyChanged(nameof(ColorTagBrush));

            if (!_updatingCustomHex)
            {
                _updatingCustomHex = true;
                try
                {
                    CustomColorHex = normalized ?? string.Empty;
                    HasInvalidCustomColor = false;
                }
                finally
                {
                    _updatingCustomHex = false;
                }
            }
        }
    }

    public IBrush? ColorTagBrush => SubscriptionColorPalette.GetBrush(ColorTag);

    public IReadOnlyList<SubscriptionColorOption> ColorPalette => SubscriptionColorPalette.Presets;

    public string CustomColorHex
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);

            if (_updatingCustomHex)
            {
                return;
            }

            _updatingCustomHex = true;
            try
            {
                if (SubscriptionColorPalette.TryNormalizeHexColor(value, out var normalized))
                {
                    HasInvalidCustomColor = false;
                    ColorTag = normalized;
                }
                else
                {
                    HasInvalidCustomColor = true;
                }
            }
            finally
            {
                _updatingCustomHex = false;
            }
        }
    } = string.Empty;

    public bool HasColorTag => !string.IsNullOrWhiteSpace(ColorTag);

    public bool HasInvalidCustomColor
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool NoLocal
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public SubscriptionsPageViewModel OwnerPage { get; } = ownerPage;

    public QualityOfServiceLevelSelectorViewModel QualityOfServiceLevel { get; } = new();

    public SubscriptionResponseViewModel Response { get; } = new();

    public bool RetainAsPublished
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public RetainHandlingSelectorViewModel RetainHandling { get; } = new();

    public string Topic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public UserPropertiesViewModel UserProperties { get; } = new();

    public void SelectColorTag(string? hex)
    {
        ColorTag = hex;
    }

    public void ClearColorTag()
    {
        ColorTag = null;
    }

    public Task Subscribe()
    {
        return OwnerPage.SubscribeItem(this);
    }

    public Task Unsubscribe()
    {
        return OwnerPage.UnsubscribeItem(this);
    }
}
