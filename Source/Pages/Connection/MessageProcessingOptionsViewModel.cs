using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class MessageProcessingOptionsViewModel : BaseViewModel
{
    public const int DefaultMaxUiItems = 50_000;
    public const int MinMaxUiItems = 1_000;
    public const int MaxMaxUiItems = 100_000;
    public const bool DefaultDropMessagesOnOverload = true;

    /// <summary>
    /// Maximum items kept in each UI-bound list (Inflight, Packet Inspector, Log).
    /// When exceeded, the oldest items are trimmed in batches.
    /// </summary>
    public int MaxUiItems
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = DefaultMaxUiItems;

    /// <summary>
    /// When true, oldest queued messages are dropped if the internal channel fills up
    /// (for example when message processing cannot keep up with incoming traffic).
    /// When false, the channel waits instead of dropping and defers QoS 1/2 acknowledgments
    /// (for QoS 0, MQTTnet continues buffering internally).
    /// </summary>
    public bool DropMessagesOnOverload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = DefaultDropMessagesOnOverload;
}
