using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt;
using MQTTnet.Diagnostics.PacketInspection;
using ReactiveUI;

namespace mqttMultimeter.Pages.PacketInspector;

public sealed class PacketInspectorPageViewModel : StreamRecordingPageViewModelBase<PacketViewModel>
{
    readonly IMqttClientService _mqttClientService;
    int _number;

    public PacketInspectorPageViewModel(IMqttClientService mqttClientService)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));

        Packets = BindStreamItems(null, nameof(HasPackets), nameof(PacketCount));

        _mqttClientService.PacketStreamConnected += OnPacketStreamConnected;
        _mqttClientService.PacketStreamDisconnected += DisconnectBufferedStream;
    }

    public bool HasPackets => Packets.Count > 0;

    public int PacketCount => Packets.Count;

    public bool HasSelectedPacket => SelectedPacket is not null;

    public bool MaskSensitiveCredentials
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public ReadOnlyObservableCollection<PacketViewModel> Packets { get; }

    public PacketViewModel? SelectedPacket
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(SelectedPacketData));
            this.RaisePropertyChanged(nameof(HasSelectedPacket));
        }
    }

    public byte[]? SelectedPacketData => SelectedPacket?.Data;

    public override void StartStopRecording()
    {
        try
        {
            if (IsRecordingEnabled)
            {
                _mqttClientService.StopInspectingPackets();
            }
            else
            {
                _mqttClientService.StartInspectingPackets();
            }

            IsRecordingEnabled = !IsRecordingEnabled;
        }
        catch (Exception e)
        {
            App.ShowException(e);
        }
    }

    public override void ClearItems()
    {
        SelectedPacket = null;
        Interlocked.Exchange(ref _number, 0);
        base.ClearItems();
    }

    PacketViewModel MapPacket(InspectMqttPacketEventArgs args)
    {
        var rawBuffer = args.Buffer ?? [];
        var processed = MqttPacketAuthMasker.Process(rawBuffer, MaskSensitiveCredentials);

        return new PacketViewModel
        {
            Number = Interlocked.Increment(ref _number) - 1,
            Type = PacketControlTypeFormatter.Format(rawBuffer),
            Data = processed.Buffer,
            Length = rawBuffer.Length,
            IsInbound = args.Direction == MqttPacketFlowDirection.Inbound,
            AuthSummary = processed.AuthSummary,
            WasMasked = processed.WasMasked
        };
    }

    void OnPacketStreamConnected(StreamConnectedEventArgs<InspectMqttPacketEventArgs> args)
    {
        ConnectBufferedStream(args, _ => IsRecordingEnabled, MapPacket);
    }
}
