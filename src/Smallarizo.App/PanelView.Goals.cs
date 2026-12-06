using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class PanelView
{
    FrameworkElement DropState()
    {
        if (dropState != null)
        {
            RefreshSizePickers();
            return dropState;
        }
        var hero = Track(new GoalTile(state, Goal.Auto, TileStyle.Hero));
        var fit = Track(new GoalTile(state, Goal.CustomSize, TileStyle.Wide));
        var group = new Border
        {
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(12),
            Background = Ui.Brush("SubtleFillColorTertiaryBrush"),
            BorderBrush = Ui.CardStroke,
            BorderThickness = new Thickness(1),
            Child = Ui.Stack(8, Orientation.Vertical, fit.Element, SizePicker(true)),
        };
        var smallest = Track(new GoalTile(state, Goal.Smallest, TileStyle.Wide));
        var choose = PickButtons.Row(state.ChooseFilesThenGoal, state.ChooseFoldersThenGoal, L.T("Choose images or PDFs, then pick a goal"));
        var paste = Ui.Caption(L.T("Ctrl+V pastes an image from the clipboard"));
        paste.HorizontalAlignment = HorizontalAlignment.Center;
        dropState = Ui.Stack(8, Orientation.Vertical, hero.Element, group, smallest.Element, choose, paste);
        DropTargetsRebuilt?.Invoke();
        return dropState;
    }

    GoalTile Track(GoalTile tile)
    {
        tiles.Add(tile);
        return tile;
    }

    FrameworkElement AddMore()
    {
        var first = state.LastGoal;
        if (addMore != null && addMoreFirst == first) return addMore;
        if (addMore != null) tiles.RemoveAll(t => addMoreTiles.Contains(t));
        addMoreTiles.Clear();
        addMoreFirst = first;
        var wide = new GoalTile(state, first, TileStyle.Wide);
        addMoreTiles.Add(wide);
        var others = GoalExtensions.Offered.Where(g => g != first).Select(g => new GoalTile(state, g, TileStyle.Compact)).ToList();
        addMoreTiles.AddRange(others);
        tiles.AddRange(addMoreTiles);
        var row = Ui.EqualColumns(8, others.Select(o => (UIElement)o.Element).ToArray());
        addMore = Ui.Stack(8, Orientation.Vertical, wide.Element, row);
        DropTargetsRebuilt?.Invoke();
        return addMore;
    }

    FrameworkElement SizePicker(bool keep)
    {
        var options = TargetSizes.OrderedOptions(state.Settings.CustomTargetMB);
        var grid = new Grid { ColumnSpacing = 4 };
        var buttons = new List<ToggleButton>();
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            var button = new ToggleButton
            {
                Content = Texts.SizeTitle(option),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(2, 3, 2, 4),
                FontSize = 12,
                MinHeight = 0,
            };
            AutomationProperties.SetName(button, option.IsCustom ? L.T("{0}, custom size", Formatting.Bytes(option.Bytes)) : Formatting.Bytes(option.Bytes));
            button.Click += (_, _) =>
            {
                state.Settings.TargetChoice = option.Choice;
                RefreshSizePickers();
                RefreshHover();
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Ui.Star });
            Grid.SetColumn(button, i);
            grid.Children.Add(button);
            buttons.Add(button);
        }
        var stack = Ui.Stack(4, Orientation.Vertical, grid);
        if (options.Any(o => o.IsCustom)) stack.Children.Add(Ui.Small(L.T("✎ custom size – change it in Settings")));
        stack.Margin = new Thickness(4, 0, 4, 2);
        AutomationProperties.SetName(stack, L.T("Size limit for “Fit to size”"));
        ToolTipService.SetToolTip(stack, L.T("Set your own size in Settings under “Saving”."));
        if (keep) sizePickers.Add((grid, buttons, options));
        Select(buttons, options);
        return stack;
    }

    void Select(List<ToggleButton> buttons, List<TargetSizeOption> options)
    {
        var selected = TargetSizes.DisplayedSelection(state.Settings.TargetChoice, state.Settings.CustomTargetMB);
        for (var i = 0; i < buttons.Count; i++) buttons[i].IsChecked = options[i].Choice == selected;
    }

    void RefreshSizePickers()
    {
        var options = TargetSizes.OrderedOptions(state.Settings.CustomTargetMB);
        foreach (var (grid, buttons, shown) in sizePickers)
        {
            if (!shown.SequenceEqual(options))
            {
                dropState = null;
                tiles.RemoveAll(t => !addMoreTiles.Contains(t));
                sizePickers.Clear();
                return;
            }
            Select(buttons, options);
        }
    }

    FrameworkElement GoalChoice()
    {
        var pending = state.PendingPaths;
        var stack = Ui.Stack(8);
        stack.Children.Add(Ui.Text(L.Plural(pending.Count, "{0} files ready", pending.Count), 13, null, Ui.Secondary));
        var onlySvg = pending.Count > 0 && pending.All(p => Path.GetExtension(p).Equals(".svg", StringComparison.OrdinalIgnoreCase));
        foreach (var goal in GoalExtensions.Offered)
        {
            var icon = Ui.Icon(goal.Glyph(), 18, Ui.Accent);
            var text = Ui.Stack(2, Orientation.Vertical,
                Ui.Text(goal.Title(), 14, FontWeights.Medium),
                Ui.Caption(goal.Subtitle(state.Settings.TargetBytes)));
            var row = Ui.Columns((icon, new GridLength(28)), (text, Ui.Star));
            var button = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
                IsEnabled = !onlySvg || goal == Goal.Auto,
            };
            var chosen = goal;
            button.Click += (_, _) => state.Choose(chosen);
            AutomationProperties.SetName(button, goal.Title());
            stack.Children.Add(button);
        }
        if (onlySvg) stack.Children.Add(Ui.Caption(L.T("For SVG there is only “Automatic”: the graphic is cleaned up and stays perfectly sharp.")));
        else if (pending.Count > 0) stack.Children.Add(SizePicker(false));
        stack.Children.Add(Ui.Link(L.T("Cancel"), state.CancelGoalChoice));
        return stack;
    }
}
