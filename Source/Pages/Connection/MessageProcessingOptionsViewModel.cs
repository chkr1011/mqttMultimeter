using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class MessageProcessingOptionsViewModel : BaseViewModel
{
    public const int DefaultMaxUiItems = 50_000;
    public const int MinMaxUiItems = 1_000;
    public const int MaxMaxUiItems = 1_000_000;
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
    /// When true, oldest queued messages are dropped if the internal channel fills up,
    /// keeping the UI responsive and up to date on busy brokers.
    /// When false, backpressure (wait mode) is applied for lossless processing.
    /// </summary>
    public bool DropMessagesOnOverload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = DefaultDropMessagesOnOverload;
}
