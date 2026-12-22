using System;
using System.Collections.Generic;
using mqttMultimeter.Common;

namespace mqttMultimeter.Pages.Settings;

public sealed class SettingsPageViewModel : BasePageViewModel
{
    public SettingsPageViewModel(IEnumerable<SettingsSectionViewModel> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        Sections = [.. sections];
    }

    public IReadOnlyList<SettingsSectionViewModel> Sections { get; }
}
