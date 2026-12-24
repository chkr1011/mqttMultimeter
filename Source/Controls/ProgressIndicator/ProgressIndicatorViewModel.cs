using mqttMultimeter.Common;
using ReactiveUI;

namespace mqttMultimeter.Controls;

public sealed class ProgressIndicatorViewModel : BaseViewModel
{
    public object? Message
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public static ProgressIndicatorViewModel Create(string message)
    {
        return new ProgressIndicatorViewModel
        {
            Message = message
        };
    }
}