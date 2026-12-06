using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Smallarizo.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Smallarizo.App;

public sealed class GoalTile
{
    readonly AppState state;
    readonly Goal goal;
    readonly TileStyle style;
    readonly Button button;
    readonly FontIcon icon;
    readonly TextBlock subtitle;
    readonly Rectangle? dashes;
    readonly ScaleTransform scale = new() { ScaleX = 1, ScaleY = 1 };

    public GoalTile(AppState state, Goal goal, TileStyle style)
    {
        this.state = state;
        this.goal = goal;
        this.style = style;
        var radius = style == TileStyle.Hero ? 12 : 8;
        icon = Ui.Icon(goal.Glyph(), style == TileStyle.Hero ? 28 : 18, Ui.Accent);
        subtitle = Ui.Text("", style == TileStyle.Hero ? 13 : 12, null, Ui.Secondary, style != TileStyle.Compact, style == TileStyle.Compact ? 1 : 2);
        var title = Ui.Text(goal.Title(), style == TileStyle.Hero ? 18 : 14, style == TileStyle.Hero ? FontWeights.SemiBold : FontWeights.Medium, null, true, 2);
        UIElement content;
        switch (style)
        {
            case TileStyle.Hero:
                var circle = new Border { Width = 60, Height = 60, CornerRadius = new CornerRadius(30), Child = icon, Background = Ui.AccentTint(0x24), HorizontalAlignment = HorizontalAlignment.Center };
                title.HorizontalAlignment = HorizontalAlignment.Center;
                title.TextAlignment = TextAlignment.Center;
                subtitle.HorizontalAlignment = HorizontalAlignment.Center;
                subtitle.TextAlignment = TextAlignment.Center;
                var stack = Ui.Stack(10, Orientation.Vertical, circle, Ui.Stack(2, Orientation.Vertical, title, subtitle));
                stack.VerticalAlignment = VerticalAlignment.Center;
                stack.Margin = new Thickness(12, 0, 12, 0);
                dashes = new Rectangle { RadiusX = radius, RadiusY = radius, StrokeThickness = 1, StrokeDashArray = [6, 5], Stroke = Ui.Brush("ControlStrongStrokeColorDefaultBrush"), IsHitTestVisible = false };
                var grid = new Grid { Height = 176 };
                grid.Children.Add(dashes);
                grid.Children.Add(stack);
                content = grid;
                break;
            case TileStyle.Compact:
                var compact = Ui.Stack(6, Orientation.Vertical, icon, Ui.Stack(1, Orientation.Vertical, title, subtitle));
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                compact.Margin = new Thickness(12);
                content = new Grid { Height = 96, Children = { compact } };
                break;
            default:
                var row = Ui.Columns((icon, new GridLength(28)), (Ui.Stack(0, Orientation.Vertical, title, subtitle), Ui.Star));
                row.VerticalAlignment = VerticalAlignment.Center;
                row.Margin = new Thickness(12, 0, 12, 0);
                content = new Grid { Height = 52, Children = { row } };
                break;
        }
        button = new Button
        {
            Content = content,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            CornerRadius = new CornerRadius(radius),
            Background = Ui.SubtleFill,
            BorderBrush = style == TileStyle.Hero ? null : Ui.CardStroke,
            BorderThickness = new Thickness(style == TileStyle.Hero ? 0 : 1),
            AllowDrop = true,
            RenderTransform = scale,
            RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
        };
        button.Click += (_, _) => state.ChooseFiles(goal);
        button.DragEnter += OnDragEnter;
        button.DragOver += OnDragOver;
        button.DragLeave += (_, _) => state.DropHoverChanged(goal, false);
        button.Drop += OnDrop;
        AutomationProperties.SetName(button, goal.Title());
        AutomationProperties.SetHelpText(button, L.T("Drop images here or click to choose images."));
        Refresh();
    }

    public Button Element => button;

    static bool Acceptable(DataPackageView view) => view.Contains(StandardDataFormats.StorageItems) || view.Contains(StandardDataFormats.Bitmap);

    void OnDragEnter(object sender, DragEventArgs e)
    {
        if (!Acceptable(e.DataView))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.IsGlyphVisible = false;
        e.DragUIOverride.Caption = goal.Title();
        state.DropHoverChanged(goal, true);
    }

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = Acceptable(e.DataView) ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    async void OnDrop(object sender, DragEventArgs e)
    {
        var deferral = e.GetDeferral();
        List<string> paths;
        try
        {
            paths = await Inbox.FromDataView(e.DataView, AppState.NewInboxFolder());
            e.AcceptedOperation = paths.Count > 0 ? DataPackageOperation.Copy : DataPackageOperation.None;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("drop read failed: " + exception.GetType().Name);
            paths = [];
        }
        finally
        {
            deferral.Complete();
        }
        if (paths.Count > 0) state.ReceiveDrop(paths, goal);
        else state.DropHoverChanged(goal, false);
    }

    public void Refresh()
    {
        var targeted = state.HoveredGoal == goal;
        var dimmed = state.HoveredGoal != null && !targeted;
        var subtitleText = goal.Subtitle(state.Settings.TargetBytes);
        if (style == TileStyle.Hero)
        {
            subtitleText = targeted ? L.T("Release to shrink") : state.DragConversionHint ?? subtitleText;
            icon.Glyph = targeted ? "" : goal.Glyph();
        }
        subtitle.Text = subtitleText;
        AutomationProperties.SetItemStatus(button, subtitleText);
        button.Opacity = dimmed ? 0.55 : 1;
        var factor = !targeted ? 1 : style == TileStyle.Hero ? 1.02 : 1.03;
        if (!App.AnimationsEnabled) factor = 1;
        scale.ScaleX = factor;
        scale.ScaleY = factor;
        button.Background = targeted ? Ui.AccentTint(0x29) : Ui.SubtleFill;
        if (style == TileStyle.Hero)
        {
            dashes!.Stroke = targeted ? Ui.Accent : Ui.Brush("ControlStrongStrokeColorDefaultBrush");
            dashes.StrokeThickness = targeted ? 2 : 1;
            dashes.StrokeDashArray = targeted ? [] : [6, 5];
        }
        else
        {
            button.BorderBrush = targeted ? Ui.Accent : Ui.CardStroke;
            button.BorderThickness = new Thickness(targeted ? 2 : 1);
        }
    }
}
