using mqttMultimeter.Common;

namespace mqttMultimeter.Pages.Settings;

/// <summary>
/// One section of the settings page. Register it as this type and the page shows it.
/// </summary>
public abstract class SettingsSectionViewModel : BaseViewModel
{
    public abstract string Title { get; }
}
