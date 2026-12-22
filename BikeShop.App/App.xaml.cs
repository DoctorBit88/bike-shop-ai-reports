using System.Windows;
using DevExpress.AIIntegration;
using DevExpress.Xpf.Core;
using Microsoft.Extensions.AI;

namespace BikeShop.App;

public partial class App : Application
{
    static App() => CompatibilitySettings.UseLightweightThemes = true;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeHelper.ApplicationThemeName = LightweightTheme.Win11Light.Name;

        IChatClient model;
        try
        {
            model = e.Args.Contains("--demo") ? DemoModel.Create() : AzureModel.FromEnvironment();
        }
        catch (InvalidOperationException ex)
        {
            DXMessageBox.Show(ex.Message, "Bike Shop Reports", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }

        var viewModel = new ReportsViewModel(model);
        // The chat control looks for its client in this container: register it before creating the window.
        AIExtensionsContainerDesktop.Default.RegisterChatClient(viewModel.ChatClient);
        new MainWindow { DataContext = viewModel }.Show();
    }
}
