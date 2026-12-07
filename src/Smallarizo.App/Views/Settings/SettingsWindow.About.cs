using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Shell;
using static Smallarizo.App.SettingsControls;

namespace Smallarizo.App;

public sealed partial class SettingsWindow
{
    async Task ConfirmRestart()
    {
        if (state.Items.Count > 0)
        {
            var dialog = new ContentDialog
            {
                Title = L.T("Restart Smallarizo?"),
                Content = L.T("Open results will be closed. They stay in the history for 24 hours."),
                PrimaryButtonText = L.T("Restart"),
                CloseButtonText = L.T("Cancel"),
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = window.Content.XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        await App.Restart();
    }

    FrameworkElement About()
    {
        var shield = Ui.Icon("", 16, Ui.Secondary);
        shield.VerticalAlignment = VerticalAlignment.Top;
        var offline = Ui.Columns((shield, Ui.Auto), (Ui.Text(L.T("Smallarizo works completely offline. Your images never leave this PC, and your originals are never changed, moved or deleted."), 14, null, Ui.Secondary), Ui.Star));
        var version = Ui.Text(App.VersionText, 14, null, Ui.Secondary, false);
        version.IsTextSelectionEnabled = true;
        var license = Ui.Text("Smallarizo – " + LicenseEntry.OwnLicense, 14, null, Ui.Secondary, false);
        var openLicenses = new Button { Content = L.T("Open-source licences") };
        openLicenses.Click += (_, _) =>
        {
            licenses ??= new LicensesWindow();
            licenses.Show();
        };
        var showLog = new Button { Content = L.T("Show log") };
        ToolTipService.SetToolTip(showLog, L.T("The log contains no file contents and never leaves this PC."));
        showLog.Click += (_, _) => ShellActions.RevealInExplorer(new[] { Smallarizo.Storage.AppLog.FilePath });
        var quitButton = new Button { Content = L.T("Quit") };
        quitButton.Click += (_, _) => quit();
        var buttons = Ui.Stack(8, Orientation.Horizontal, openLicenses, showLog);
        return Section(offline, Labeled(L.T("Version"), version), Labeled(L.T("License"), license), Ui.Columns((buttons, Ui.Auto), (new Grid(), Ui.Star), (quitButton, Ui.Auto)));
    }
}
