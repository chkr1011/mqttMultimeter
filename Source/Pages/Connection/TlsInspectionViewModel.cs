using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Tls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class TlsInspectionViewModel : BaseViewModel
{
    public bool HasReport
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsInspecting
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EndpointDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string EffectiveSniDisplay
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool HandshakeSucceeded
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? HandshakeError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasHandshakeError => !string.IsNullOrWhiteSpace(HandshakeError);

    public string NegotiatedProtocol
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string NegotiatedCipherSuite
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public string NegotiatedAlpn
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "—";

    public bool ValidationPassed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ValidationStatusBadge
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string LeafSha256Fingerprint
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool CanPinLeafCertificate => !string.IsNullOrWhiteSpace(LeafSha256Fingerprint);

    public ObservableCollection<string> ValidationErrors { get; } = [];

    public bool HasValidationErrors => ValidationErrors.Count > 0;

    public ObservableCollection<string> ValidationWarnings { get; } = [];

    public bool HasValidationWarnings => ValidationWarnings.Count > 0;

    public ObservableCollection<TlsCertificateChainEntry> CertificateChain { get; } = [];

    public bool HasCertificateChain => CertificateChain.Count > 0;

    public void ApplyReport(TlsInspectionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        HasReport = true;
        EndpointDisplay = $"{report.Host}:{report.Port}";
        EffectiveSniDisplay = report.EffectiveTargetHost;
        HandshakeSucceeded = report.HandshakeSucceeded;
        HandshakeError = report.HandshakeError;
        this.RaisePropertyChanged(nameof(HasHandshakeError));

        NegotiatedProtocol = report.NegotiatedProtocol;
        NegotiatedCipherSuite = report.NegotiatedCipherSuite;
        NegotiatedAlpn = report.NegotiatedAlpn;
        ValidationPassed = report.ValidationPassed;

        ValidationStatusBadge = report.ValidationPassed
            ? report.MatchedPinnedFingerprint
                ? "Trusted (Pinned SHA-256)"
                : report.UsedCustomTrustChain
                    ? "Trusted (Custom CA Chain)"
                    : "Trusted"
            : "Validation Failed";

        LeafSha256Fingerprint = report.LeafSha256Fingerprint;
        this.RaisePropertyChanged(nameof(CanPinLeafCertificate));

        ValidationErrors.Clear();
        foreach (var err in report.ValidationErrors)
        {
            ValidationErrors.Add(err);
        }

        this.RaisePropertyChanged(nameof(HasValidationErrors));

        ValidationWarnings.Clear();
        foreach (var warn in report.ValidationWarnings)
        {
            ValidationWarnings.Add(warn);
        }

        this.RaisePropertyChanged(nameof(HasValidationWarnings));

        CertificateChain.Clear();
        foreach (var entry in report.CertificateChain)
        {
            CertificateChain.Add(entry);
        }

        this.RaisePropertyChanged(nameof(HasCertificateChain));
    }

    public void Clear()
    {
        HasReport = false;
        HandshakeError = null;
        LeafSha256Fingerprint = string.Empty;
        ValidationErrors.Clear();
        ValidationWarnings.Clear();
        CertificateChain.Clear();
        this.RaisePropertyChanged(nameof(HasHandshakeError));
        this.RaisePropertyChanged(nameof(CanPinLeafCertificate));
        this.RaisePropertyChanged(nameof(HasValidationErrors));
        this.RaisePropertyChanged(nameof(HasValidationWarnings));
        this.RaisePropertyChanged(nameof(HasCertificateChain));
    }
}
