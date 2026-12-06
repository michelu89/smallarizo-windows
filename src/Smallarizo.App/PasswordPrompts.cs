using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;
using Windows.System;

namespace Smallarizo.App;

public sealed class PasswordPrompts(AppState state)
{
    readonly Dictionary<Guid, PasswordBox> passwordBoxes = [];

    public FrameworkElement Row(FileItem item)
    {
        if (!passwordBoxes.TryGetValue(item.Id, out var box))
        {
            box = new PasswordBox { PlaceholderText = L.T("Password"), FontSize = 12 };
            passwordBoxes[item.Id] = box;
        }
        Ui.Detach(box);
        var wrong = item.State.Error == CompressionError.WrongPassword;
        var label = Ui.Stack(6, Orientation.Horizontal, Ui.Icon("", 12), Ui.Text(wrong ? L.T("Wrong password for “{0}”", item.Name) : L.T("“{0}” is password protected", item.Name), 12, null, null, false, 1));
        var open = new Button { Content = L.T("Open"), IsEnabled = box.Password.Length > 0, FontSize = 12 };
        void Submit()
        {
            if (box.Password.Length == 0) return;
            var password = box.Password;
            box.Password = "";
            passwordBoxes.Remove(item.Id);
            state.Unlock(item.Id, password);
        }
        box.PasswordChanged += (_, _) => open.IsEnabled = box.Password.Length > 0;
        box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            Submit();
        };
        open.Click += (_, _) => Submit();
        var row = Ui.Columns((box, Ui.Star), (open, Ui.Auto));
        return Ui.Card(Ui.Stack(6, Orientation.Vertical, label, row));
    }

    public void Forget()
    {
        var live = state.Items.Where(i => i.NeedsPassword).Select(i => i.Id).ToHashSet();
        foreach (var id in passwordBoxes.Keys.Where(k => !live.Contains(k)).ToList()) passwordBoxes.Remove(id);
    }
}
