using Avalonia.Controls;
using Avalonia.Interactivity;

namespace mqttMultimeter.Pages.Connection;

public sealed partial class TlsCertificatesSectionView : UserControl
{
    public TlsCertificatesSectionView()
    {
        InitializeComponent();
    }

    void OnRemoveClientCertificate(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionItemViewModel connection &&
            sender is Control { DataContext: ClientCertificateItemViewModel cert })
        {
            connection.AuthenticationOptions.RemoveClientCertificate(cert);
        }
    }

    void OnRemoveCaCertificate(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionItemViewModel connection &&
            sender is Control { DataContext: CaCertificateItemViewModel ca })
        {
            connection.AuthenticationOptions.RemoveCaCertificate(ca);
        }
    }

    void OnRefreshOsStoreCertificates(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ClientCertificateItemViewModel cert })
        {
            cert.RefreshOsStoreCertificates();
        }
    }
}
