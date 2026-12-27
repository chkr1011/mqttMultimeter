using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace mqttMultimeter.Controls;

public sealed class CertificatePicker : TemplatedControl
{
    public static readonly StyledProperty<string> PathProperty =
        AvaloniaProperty.Register<CertificatePicker, string>(nameof(Path), string.Empty, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsCertificateSelectedProperty =
        AvaloniaProperty.Register<CertificatePicker, bool>(nameof(IsCertificateSelected));

    public static readonly StyledProperty<string> PlaceholderTextProperty =
        AvaloniaProperty.Register<CertificatePicker, string>(nameof(PlaceholderText), "No certificate selected");

    Button? _pickButton;
    Button? _clearButton;

    public bool IsCertificateSelected
    {
        get => GetValue(IsCertificateSelectedProperty);
        private set => SetValue(IsCertificateSelectedProperty, value);
    }

    public string Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public string PlaceholderText
    {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_pickButton is not null)
        {
            _pickButton.Click -= OnPickButtonClicked;
        }

        if (_clearButton is not null)
        {
            _clearButton.Click -= OnClearButtonClicked;
        }

        _pickButton = e.NameScope.Find<Button>("PART_PickButton");
        if (_pickButton is not null)
        {
            _pickButton.Click += OnPickButtonClicked;
        }

        _clearButton = e.NameScope.Find<Button>("PART_ClearButton");
        if (_clearButton is not null)
        {
            _clearButton.Click += OnClearButtonClicked;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == PathProperty)
        {
            IsCertificateSelected = !string.IsNullOrEmpty(Path);
        }
    }

    void OnClearButtonClicked(object? sender, RoutedEventArgs e)
    {
        Path = string.Empty;
    }

    void OnPickButtonClicked(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null)
            {
                return;
            }

            var filePickerOptions = new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Certificates & Keys")
                    {
                        Patterns = ["*.pem", "*.crt", "*.cer", "*.der", "*.pfx", "*.p12", "*.key"]
                    },
                    FilePickerFileTypes.All
                ]
            };

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(filePickerOptions);
            if (files.Count == 0)
            {
                return;
            }

            Path = files[0].Path.LocalPath;
        });
    }
}
