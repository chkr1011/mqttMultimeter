using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Diagnostics.Logger;

namespace mqttMultimeter.Pages.Log;

public sealed class LogPageViewModel : StreamRecordingPageViewModelBase<LogItemViewModel>
{
    public LogPageViewModel(IMqttClientService mqttClientService)
    {
        ArgumentNullException.ThrowIfNull(mqttClientService);

        Items = BindStreamItems(null, nameof(HasItems), nameof(ItemCount));

        mqttClientService.LogStreamConnected += OnLogStreamConnected;
        mqttClientService.LogStreamDisconnected += DisconnectBufferedStream;
    }

    public bool HasItems => Items.Count > 0;

    public int ItemCount => Items.Count;

    public ReadOnlyObservableCollection<LogItemViewModel> Items { get; }

    static LogItemViewModel MapLogEvent(MqttNetLogMessagePublishedEventArgs eventArgs) => new()
    {
        IsVerbose = eventArgs.LogMessage.Level == MqttNetLogLevel.Verbose,
        IsInformation = eventArgs.LogMessage.Level == MqttNetLogLevel.Info,
        IsWarning = eventArgs.LogMessage.Level == MqttNetLogLevel.Warning,
        IsError = eventArgs.LogMessage.Level == MqttNetLogLevel.Error,
        Timestamp = eventArgs.LogMessage.Timestamp.ToString("HH:mm:ss.fff"),
        Source = eventArgs.LogMessage.Source,
        Message = eventArgs.LogMessage.Message,
        Level = eventArgs.LogMessage.Level.ToString(),
        Exception = eventArgs.LogMessage.Exception?.ToString()
    };

    void OnLogStreamConnected(StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs> args)
    {
        ConnectBufferedStream(args, _ => IsRecordingEnabled, MapLogEvent);
    }
}
