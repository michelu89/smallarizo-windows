using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Smallarizo.Core;
using Smallarizo.Shell;
using static Smallarizo.App.SettingsControls;

namespace Smallarizo.App;

public sealed partial class SettingsWindow
{
    FrameworkElement General()
    {
        var settings = state.Settings;
        var stack = Ui.Stack(8);
        var panel = Section(
            Labeled(L.T("Show drop zone while dragging"), Toggle(L.T("Show drop zone while dragging"), settings.AutoShowPanel, v => settings.AutoShowPanel = v)),
            Ui.Caption(L.T("As soon as you drag an image, PDF or folder to the handle, the drop area slides out at the chosen position. Other files don't trigger it.")),
            Labeled(L.T("Where it appears"), PositionPicker()),
            Labeled(L.T("Screen"), Choice([(PanelScreenMode.FollowMouse, L.T("With the mouse")), (PanelScreenMode.Main, L.T("Main screen"))], settings.ScreenMode, v => settings.ScreenMode = v)),
            Ui.Caption(settings.ScreenMode == PanelScreenMode.FollowMouse
                ? L.T("Drop area and handle appear on the screen where you last used them.")
                : L.T("Drop area and handle stay on the main screen.")),
            Labeled(L.T("Show handle at the edge"), Toggle(L.T("Show handle at the edge"), settings.ShowsEdgeHandle, v => settings.ShowsEdgeHandle = v)),
            Ui.Caption(L.T("A slim handle shows where the drop area slides out. Clicking it opens or closes it.")),
            Ui.Caption(L.T("Without the handle, an invisible strip at the edge still opens the drop area when you drag files onto it.")));
        stack.Children.Add(panel);

        var language = Ui.Stack(10);
        language.Children.Add(Labeled(L.T("Language"), Choice([(AppLanguage.System, L.T("Same as system")), (AppLanguage.De, "Deutsch"), (AppLanguage.En, "English")], settings.AppLanguageValue, v => settings.AppLanguageValue = v)));
        if (settings.NeedsRestartForLanguage)
        {
            var restart = new Button { Content = L.T("Restart now"), FontSize = 12 };
            restart.Click += async (_, _) => await ConfirmRestart();
            var note = Ui.Caption(L.T("Takes effect after Smallarizo restarts."));
            note.VerticalAlignment = VerticalAlignment.Center;
            language.Children.Add(Ui.Columns((note, Ui.Star), (restart, Ui.Auto)));
        }
        language.Children.Add(Ui.Link(L.T("Change in Windows Settings …"), () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:regionlanguage"))));
        language.Children.Add(Labeled(L.T("Open at login"), Toggle(L.T("Open at login"), Autostart.IsEnabled, SetLaunchAtLogin)));
        if (launchError != null) language.Children.Add(Ui.Caption(launchError));
        language.Children.Add(Labeled(L.T("Keyboard shortcut for the drop zone"), Choice(HotKeyChoices.All.Select(c => (c, c.Title())).ToList(), settings.HotKey, v => settings.HotKey = v)));
        stack.Children.Add(Ui.Card(language, 16));

        stack.Children.Add(Header(L.T("Screenshots")));
        var shots = Ui.Stack(10);
        shots.Children.Add(Labeled(L.T("New screenshots: offer at the edge"), Toggle(L.T("New screenshots: offer at the edge"), settings.AutoScreenshots, on =>
        {
            if (on == settings.AutoScreenshots) return;
            if (on) state.ScreenshotWatcher?.Enable(WindowHandle);
            else state.ScreenshotWatcher?.Disable(null);
        })));
        shots.Children.Add(Ui.Caption(L.T("New screenshots are compressed with “Automatic” and briefly offered at the screen edge. The original stays unchanged. Smallarizo only reads the chosen folder for this – never the clipboard.")));
        if (settings.AutoScreenshots && state.ScreenshotWatcher?.Folder is string folder)
        {
            var path = Ui.Caption(folder);
            path.TextTrimming = TextTrimming.CharacterEllipsis;
            path.TextWrapping = TextWrapping.NoWrap;
            path.VerticalAlignment = VerticalAlignment.Center;
            var change = new Button { Content = L.T("Change…"), FontSize = 12 };
            change.Click += (_, _) => state.ScreenshotWatcher?.Enable(WindowHandle);
            var label = Ui.Text(L.T("Folder"), 14);
            label.VerticalAlignment = VerticalAlignment.Center;
            shots.Children.Add(Ui.Columns((label, Ui.Auto), (path, Ui.Star), (change, Ui.Auto)));
        }
        stack.Children.Add(Ui.Card(shots, 16));

        stack.Children.Add(Header(L.T("Email")));
        var recipient = new TextBox { Text = settings.MailRecipient, PlaceholderText = L.T("name@example.com"), InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.EmailSmtpAddress) } } };
        recipient.Header = L.T("Prefill recipient (optional)");
        recipient.LostFocus += (_, _) => settings.MailRecipient = recipient.Text;
        recipient.TextChanged += (_, _) => pendingRecipient = recipient.Text;
        stack.Children.Add(Section(recipient, Ui.Caption(L.T("Filled into the new email when you press “Email” below a result.")),
            Ui.Caption(MapiMail.IsAvailable() ? L.T("Your mail app supports new emails with attachments.") : L.T("No suitable mail app found – “Email” opens the share dialog instead."))));
        return stack;
    }

    async void SetLaunchAtLogin(bool enabled)
    {
        var error = await Autostart.Set(enabled);
        launchError = error;
        RebuildIfNeeded();
    }

    FrameworkElement PositionPicker()
    {
        var grid = new Grid { RowSpacing = 3, ColumnSpacing = 3, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), Background = Ui.SubtleFill };
        for (var i = 0; i < 3; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                FrameworkElement cell;
                if (PanelPositions.Grid[row][column] is PanelPosition position)
                {
                    var selected = position == state.Settings.PanelPosition;
                    var button = new Button
                    {
                        Width = 31,
                        Height = 22,
                        MinWidth = 0,
                        MinHeight = 0,
                        Padding = new Thickness(0),
                        CornerRadius = new CornerRadius(4),
                        BorderThickness = new Thickness(0),
                        Background = selected ? Ui.Accent : Ui.Brush("ControlFillColorTertiaryBrush"),
                    };
                    var chosen = position;
                    button.Click += (_, _) => state.Settings.PanelPosition = chosen;
                    AutomationProperties.SetName(button, position.Title());
                    if (selected) AutomationProperties.SetItemStatus(button, L.T("Selected"));
                    ToolTipService.SetToolTip(button, position.Title());
                    cell = button;
                }
                else
                {
                    var icon = Ui.Icon("", 11, Ui.Tertiary);
                    icon.Width = 31;
                    icon.Height = 22;
                    cell = icon;
                }
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }
}
