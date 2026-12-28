using System.Collections.ObjectModel;
using System.Security.Authentication;
using mqttMultimeter.Common;
using MQTTnet.Formatter;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class ServerOptionsViewModel : BaseViewModel
{
    EnumViewModel<MqttProtocolVersion> _selectedProtocolVersion;
    EnumViewModel<SslProtocols> _selectedTlsVersion;
    TransportViewModel _selectedTransport;

    public ServerOptionsViewModel()
    {
        Host = "localhost";
        Port = 1883;
        CommunicationTimeout = 10;

        Transports.Add(new TransportViewModel("TCP", Transport.Tcp)
        {
            IsPortAvailable = true,
            HostDisplayValue = "Host"
        });

        Transports.Add(new TransportViewModel("WebSocket", Transport.WebSocket)
        {
            HostDisplayValue = "URI"
        });

        _selectedTransport = Transports[0];

        TlsVersions.Add(new EnumViewModel<SslProtocols>("no TLS", SslProtocols.None));
#pragma warning disable SYSLIB0039
        TlsVersions.Add(new EnumViewModel<SslProtocols>("TLS 1.0", SslProtocols.Tls));
        TlsVersions.Add(new EnumViewModel<SslProtocols>("TLS 1.1", SslProtocols.Tls11));
#pragma warning restore SYSLIB0039
        TlsVersions.Add(new EnumViewModel<SslProtocols>("TLS 1.2", SslProtocols.Tls12));
        TlsVersions.Add(new EnumViewModel<SslProtocols>("TLS 1.3", SslProtocols.Tls13));
        _selectedTlsVersion = TlsVersions[0];

        ProtocolVersions.Add(new EnumViewModel<MqttProtocolVersion>("3.1.0", MqttProtocolVersion.V310));
        ProtocolVersions.Add(new EnumViewModel<MqttProtocolVersion>("3.1.1", MqttProtocolVersion.V311));
        ProtocolVersions.Add(new EnumViewModel<MqttProtocolVersion>("5.0.0", MqttProtocolVersion.V500));

        // 3.1.1 is the mostly used version so we preselect it.
        _selectedProtocolVersion = ProtocolVersions[1];

        WebSocketHeaders.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasWebSocketHeaders));
        };
    }

    public int CommunicationTimeout
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Host
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IgnoreCertificateErrors
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SniTargetHost
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string AlpnProtocols
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string PinnedCertificateSha256
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string WebSocketSubProtocols
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<WebSocketHeaderItemViewModel> WebSocketHeaders { get; } = [];

    public bool HasWebSocketHeaders => WebSocketHeaders.Count > 0;

    public int Port
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<EnumViewModel<MqttProtocolVersion>> ProtocolVersions { get; } = [];

    public ushort ReceiveMaximum
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public EnumViewModel<MqttProtocolVersion> SelectedProtocolVersion
    {
        get => _selectedProtocolVersion;
        set => this.RaiseAndSetIfChanged(ref _selectedProtocolVersion, value);
    }

    public EnumViewModel<SslProtocols> SelectedTlsVersion
    {
        get => _selectedTlsVersion;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedTlsVersion, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsTlsEnabled));
        }
    }

    public bool IsTlsEnabled => SelectedTlsVersion.Value != SslProtocols.None;

    public TransportViewModel SelectedTransport
    {
        get => _selectedTransport;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedTransport, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsWebSocketTransport));
        }
    }

    public bool IsWebSocketTransport => SelectedTransport.Value == Transport.WebSocket;

    public ObservableCollection<EnumViewModel<SslProtocols>> TlsVersions { get; } = [];

    public ObservableCollection<TransportViewModel> Transports { get; } = [];

    public WebSocketHeaderItemViewModel AddWebSocketHeader(string name = "", string value = "", bool isSecret = false)
    {
        var item = new WebSocketHeaderItemViewModel
        {
            Name = name,
            Value = value,
            IsSecret = isSecret
        };
        WebSocketHeaders.Add(item);
        return item;
    }

    public void RemoveWebSocketHeader(WebSocketHeaderItemViewModel? item)
    {
        if (item is not null)
        {
            WebSocketHeaders.Remove(item);
        }
    }

    public IReadOnlyList<string> ParseAlpnProtocols()
    {
        if (string.IsNullOrWhiteSpace(AlpnProtocols))
        {
            return [];
        }

        return AlpnProtocols
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public IReadOnlyList<string> ParseWebSocketSubProtocols()
    {
        if (string.IsNullOrWhiteSpace(WebSocketSubProtocols))
        {
            return [];
        }

        return WebSocketSubProtocols
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
