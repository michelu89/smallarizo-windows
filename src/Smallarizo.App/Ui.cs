using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace Smallarizo.App;

public static class Ui
{
    public static Brush Brush(string key)
    {
        if (Application.Current.Resources.TryGetValue(key, out var value) && value is Brush brush) return brush;
        Log.Write("brush unavailable: " + key + " " + value?.GetType().FullName);
        return new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }

    public static SolidColorBrush Solid(Windows.UI.Color color) => new(color);

    public static void MakeAccent(Control control)
    {
        var resources = control.Resources;
        resources["ButtonBackground"] = Brush("AccentFillColorDefaultBrush");
        resources["ButtonBackgroundPointerOver"] = Brush("AccentFillColorSecondaryBrush");
        resources["ButtonBackgroundPressed"] = Brush("AccentFillColorTertiaryBrush");
        resources["ButtonBackgroundDisabled"] = Brush("AccentFillColorDisabledBrush");
        resources["ButtonForeground"] = Brush("TextOnAccentFillColorPrimaryBrush");
        resources["ButtonForegroundPointerOver"] = Brush("TextOnAccentFillColorPrimaryBrush");
        resources["ButtonForegroundPressed"] = Brush("TextOnAccentFillColorSecondaryBrush");
        resources["ButtonForegroundDisabled"] = Brush("TextOnAccentFillColorDisabledBrush");
        resources["ButtonBorderBrush"] = Brush("AccentControlElevationBorderBrush");
        resources["ButtonBorderBrushPointerOver"] = Brush("AccentControlElevationBorderBrush");
        resources["ButtonBorderBrushPressed"] = Brush("ControlFillColorTransparentBrush");
        resources["ButtonBorderBrushDisabled"] = Brush("ControlFillColorTransparentBrush");
    }

    public static Brush Accent => Brush("AccentFillColorDefaultBrush");

    public static Brush AccentTint(byte alpha)
    {
        var accent = Accent is SolidColorBrush solid ? solid.Color : BrandColors.Light;
        return Solid(Windows.UI.Color.FromArgb(alpha, accent.R, accent.G, accent.B));
    }
    public static Brush Secondary => Brush("TextFillColorSecondaryBrush");
    public static Brush Tertiary => Brush("TextFillColorTertiaryBrush");
    public static Brush CardFill => Brush("CardBackgroundFillColorDefaultBrush");
    public static Brush SubtleFill => Brush("SubtleFillColorSecondaryBrush");
    public static Brush CardStroke => Brush("CardStrokeColorDefaultBrush");
    public static Brush Caution => Solid(Windows.UI.Color.FromArgb(255, 0xF7, 0x8C, 0x1E));

    public static TextBlock Text(string text, double size = 14, FontWeight? weight = null, Brush? brush = null, bool wrap = true, int maxLines = 0)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = maxLines,
        };
        if (weight is FontWeight w) block.FontWeight = w;
        if (brush != null) block.Foreground = brush;
        return block;
    }

    public static TextBlock Caption(string text, Brush? brush = null) => Text(text, 12, null, brush ?? Secondary);

    public static TextBlock Small(string text, Brush? brush = null) => Text(text, 11, null, brush ?? Secondary);

    public static FontIcon Icon(string glyph, double size = 16, Brush? brush = null)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = size, FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets") };
        if (brush != null) icon.Foreground = brush;
        return icon;
    }

    public static StackPanel Stack(double spacing = 8, Orientation orientation = Orientation.Vertical, params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = spacing, Orientation = orientation };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    public static Border Card(UIElement child, double padding = 10, double radius = 8) => new()
    {
        Child = child,
        Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(radius),
        Background = CardFill,
        BorderBrush = CardStroke,
        BorderThickness = new Thickness(1),
    };

    public static Button Button(string title, Action click, string? glyph = null, bool accent = false, string? tooltip = null, bool stacked = false)
    {
        object content = title;
        if (glyph != null)
        {
            var panel = new StackPanel { Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal, Spacing = stacked ? 3 : 8, HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(Icon(glyph, stacked ? 16 : 14));
            panel.Children.Add(new TextBlock { Text = title, FontSize = stacked ? 12 : 14, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            content = panel;
        }
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (accent) MakeAccent(button);
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, title);
        if (tooltip != null) ToolTipService.SetToolTip(button, tooltip);
        return button;
    }

    public static HyperlinkButton Link(string title, Action click, double size = 12, string? tooltip = null)
    {
        var link = new HyperlinkButton { Content = new TextBlock { Text = title, FontSize = size, TextWrapping = TextWrapping.Wrap }, Padding = new Thickness(0), MinHeight = 0 };
        link.Click += (_, _) => click();
        AutomationProperties.SetName(link, title);
        if (tooltip != null) ToolTipService.SetToolTip(link, tooltip);
        return link;
    }

    public static Button CircleButton(string glyph, string name, Action click, double size = 22)
    {
        var button = new Button
        {
            Content = Icon(glyph, size * 0.45, Secondary),
            Width = size,
            Height = size,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            CornerRadius = new CornerRadius(size / 2),
            Background = SubtleFill,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    public static Grid Columns(params (UIElement Element, GridLength Width)[] cells)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = cells[i].Width });
            Grid.SetColumn((FrameworkElement)cells[i].Element, i);
            grid.Children.Add(cells[i].Element);
        }
        return grid;
    }

    public static Grid EqualColumns(double spacing, params UIElement[] elements)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        for (var i = 0; i < elements.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Star });
            Grid.SetColumn((FrameworkElement)elements[i], i);
            grid.Children.Add(elements[i]);
        }
        return grid;
    }

    public static void Announce(UIElement source, string message, AutomationNotificationKind kind, AutomationNotificationProcessing processing, string activity)
    {
        var peer = FrameworkElementAutomationPeer.FromElement(source) ?? FrameworkElementAutomationPeer.CreatePeerForElement(source);
        peer?.RaiseNotificationEvent(kind, processing, message, activity);
    }

    public static Border Square(ImageSource? image, double size, double radius)
    {
        UIElement content = image != null
            ? new Image { Source = image, Stretch = Stretch.UniformToFill, Width = size, Height = size }
            : Icon("", size * 0.4, Secondary);
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Background = SubtleFill,
            Child = content,
        };
    }

    public static GridLength Star => new(1, GridUnitType.Star);
    public static GridLength Auto => GridLength.Auto;

    public static void Detach(UIElement element)
    {
        switch (VisualTreeHelper.GetParent(element))
        {
            case Panel panel:
                panel.Children.Remove(element);
                break;
            case Border border:
                border.Child = null;
                break;
            case ContentControl control:
                control.Content = null;
                break;
        }
    }
}
