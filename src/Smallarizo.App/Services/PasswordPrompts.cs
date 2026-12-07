using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;
using Windows.System;

namespace Smallarizo.App;

public sealed class PasswordPrompts(AppState state)
{
    sealed class Prompt
    {
        public required PasswordBox Box { get; init; }
        public Button? Open { get; set; }
    }

    readonly Dictionary<Guid, Prompt> prompts = [];

    public FrameworkElement Row(FileItem item)
    {
        var prompt = PromptFor(item.Id);
        var box = prompt.Box;
        Ui.Detach(box);
        var wrong = item.State.Error == CompressionError.WrongPassword;
        var label = Ui.Stack(6, Orientation.Horizontal, Ui.Icon("", 12), Ui.Text(wrong ? L.T("Wrong password for “{0}”", item.Name) : L.T("“{0}” is password protected", item.Name), 12, null, null, false, 1));
        var open = new Button { Content = L.T("Open"), IsEnabled = box.Password.Length > 0, FontSize = 12 };
        open.Click += (_, _) => Submit(item.Id);
        prompt.Open = open;
        var row = Ui.Columns((box, Ui.Star), (open, Ui.Auto));
        return Ui.Card(Ui.Stack(6, Orientation.Vertical, label, row));
    }

    Prompt PromptFor(Guid id)
    {
        if (prompts.TryGetValue(id, out var existing)) return existing;
        var prompt = new Prompt { Box = new PasswordBox { PlaceholderText = L.T("Password"), FontSize = 12 } };
        prompt.Box.PasswordChanged += (_, _) =>
        {
            if (prompt.Open != null) prompt.Open.IsEnabled = prompt.Box.Password.Length > 0;
        };
        prompt.Box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            Submit(id);
        };
        prompts[id] = prompt;
        return prompt;
    }

    void Submit(Guid id)
    {
        if (!prompts.TryGetValue(id, out var prompt) || prompt.Box.Password.Length == 0) return;
        var password = prompt.Box.Password;
        prompt.Box.Password = "";
        prompts.Remove(id);
        state.Unlock(id, password);
    }

    public void Forget()
    {
        var live = state.Items.Where(i => i.NeedsPassword).Select(i => i.Id).ToHashSet();
        foreach (var id in prompts.Keys.Where(k => !live.Contains(k)).ToList()) prompts.Remove(id);
    }
}
