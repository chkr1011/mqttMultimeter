using Avalonia.Controls;
using ReactiveUI;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptsPageView : UserControl
{
    public ScriptsPageView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is not ScriptsPageViewModel vm)
        {
            TemplatesButton.Flyout = null;
            return;
        }

        var flyout = new MenuFlyout();
        foreach (var template in vm.Templates)
        {
            var captured = template;
            var menuItem = new MenuItem
            {
                Header = captured.Name,
                Command = ReactiveCommand.Create(() => vm.AddFromTemplate(captured))
            };
            ToolTip.SetTip(menuItem, captured.Description);
            flyout.Items.Add(menuItem);
        }

        TemplatesButton.Flyout = flyout;
    }
}
