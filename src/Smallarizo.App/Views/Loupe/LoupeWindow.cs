using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Smallarizo.Core;
using Smallarizo.Shell;
using Windows.System;

namespace Smallarizo.App;

public sealed partial class LoupeWindow
{
    enum Zoom
    {
        Fit,
        Actual,
        Double,
    }

    readonly Window window;
    readonly string originalPath;
    readonly string resultPath;
    readonly bool allowsZoom;
    readonly Grid surface = new();
    readonly ScrollViewer scroller = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, ZoomMode = ZoomMode.Disabled };
    readonly Image original = new() { Stretch = Stretch.Fill };
    readonly Image result = new() { Stretch = Stretch.Fill };
    readonly Rectangle divider = new() { Width = 2, Fill = Ui.Solid(Microsoft.UI.Colors.White), HorizontalAlignment = HorizontalAlignment.Left };
    readonly RectangleGeometry clip = new();
    readonly Slider slider = new() { Minimum = 0, Maximum = 100, Value = 50, StepFrequency = 1 };
    readonly List<ToggleButton> zoomButtons = [];
    readonly StackPanel zoomRow = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    int pixelWidth = 1;
    int pixelHeight = 1;
    double split = 0.5;
    Zoom zoom = Zoom.Fit;
    bool showsZoom;
    bool dragging;

    LoupeWindow(string originalPath, string resultPath, bool allowsZoom)
    {
        this.originalPath = originalPath;
        this.resultPath = resultPath;
        this.allowsZoom = allowsZoom;
        window = new Window { Title = L.T("Comparison – {0}", System.IO.Path.GetFileName(resultPath)), SystemBackdrop = new MicaBackdrop() };
        window.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Smallarizo.ico"));
        window.Closed += (_, _) => Open.Remove(this);
    }

    static readonly List<LoupeWindow> Open = [];

    public static void Show(JobResult jobResult, bool zoomable)
    {
        var loupe = new LoupeWindow(jobResult.SourcePath, jobResult.OutputPath, zoomable);
        Open.Add(loupe);
        if (jobResult.OutputKind == ImageKind.Pdf) loupe.BuildPdf();
        else loupe.BuildImage();
        var handle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(loupe.window.AppWindow.Id);
        var scale = ShellActions.ScaleFor(handle);
        loupe.window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(900 * scale), (int)(640 * scale)));
        loupe.window.Activate();
        ShellActions.Activate(handle);
    }

#if SMZ_DIAGNOSTICS
    public static async Task<FrameworkElement> SnapshotContent(JobResult jobResult)
    {
        var loupe = new LoupeWindow(jobResult.SourcePath, jobResult.OutputPath, false);
        loupe.BuildImage();
        await Task.Delay(1500);
        var content = (FrameworkElement)loupe.window.Content;
        loupe.window.Content = null;
        loupe.window.Close();
        return content;
    }

#endif
    public static void CloseAll()
    {
        foreach (var loupe in Open.ToList()) loupe.window.Close();
    }

    void BuildImage()
    {
        var originalLabel = Ui.Text(L.T("Original"), 14, FontWeights.SemiBold, null, false);
        var resultLabel = Ui.Text(L.T("Result"), 14, FontWeights.SemiBold, null, false);
        resultLabel.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (var (z, title) in new[] { (Zoom.Fit, L.T("Fit")), (Zoom.Actual, L.T("100%")), (Zoom.Double, L.T("200%")) })
        {
            var button = new ToggleButton { Content = title, MinWidth = 72, IsChecked = z == zoom };
            var value = z;
            button.Click += (_, _) => SetZoom(value);
            zoomButtons.Add(button);
            zoomRow.Children.Add(button);
        }
        AutomationProperties.SetName(zoomRow, L.T("Zoom"));
        var center = Ui.Stack(8, Orientation.Horizontal);
        center.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(zoomRow);
        zoomRow.Visibility = allowsZoom ? Visibility.Visible : Visibility.Collapsed;
        if (!allowsZoom)
        {
            var loupeButton = new Button();
            void UpdateLoupe()
            {
                loupeButton.Content = Ui.Stack(6, Orientation.Horizontal, Ui.Icon(showsZoom ? "" : "", 14), new TextBlock { Text = showsZoom ? L.T("Fit") : L.T("Loupe") });
                AutomationProperties.SetName(loupeButton, showsZoom ? L.T("Fit") : L.T("Loupe"));
            }
            UpdateLoupe();
            ToolTipService.SetToolTip(loupeButton, L.T("Zoom to 100 % or 200 % with the loupe"));
            loupeButton.Click += (_, _) =>
            {
                showsZoom = !showsZoom;
                zoomRow.Visibility = showsZoom ? Visibility.Visible : Visibility.Collapsed;
                if (!showsZoom) SetZoom(Zoom.Fit);
                UpdateLoupe();
            };
            center.Children.Add(loupeButton);
        }
        var header = Ui.Columns((originalLabel, Ui.Auto), (center, Ui.Star), (resultLabel, Ui.Auto));
        header.Padding = new Thickness(12);

        result.Clip = clip;
        surface.Children.Add(original);
        surface.Children.Add(result);
        surface.Children.Add(divider);
        surface.Background = Ui.Solid(Microsoft.UI.Colors.Transparent);
        surface.HorizontalAlignment = HorizontalAlignment.Center;
        surface.VerticalAlignment = VerticalAlignment.Center;
        surface.PointerPressed += (_, e) =>
        {
            dragging = surface.CapturePointer(e.Pointer);
            Track(e);
        };
        surface.PointerMoved += (_, e) =>
        {
            if (dragging) Track(e);
        };
        surface.PointerReleased += (_, e) =>
        {
            dragging = false;
            surface.ReleasePointerCapture(e.Pointer);
        };
        AutomationProperties.SetName(surface, L.T("Before/after comparison"));
        scroller.Content = surface;
        scroller.Background = Ui.Brush("LayerFillColorDefaultBrush");
        scroller.SizeChanged += (_, _) => Layout();

        slider.ValueChanged += (_, e) =>
        {
            split = e.NewValue / 100;
            ApplySplit();
        };
        AutomationProperties.SetName(slider, L.T("Divider"));
        var sliderIcon = Ui.Icon("", 14, Ui.Secondary);
        sliderIcon.VerticalAlignment = VerticalAlignment.Center;
        var footer = Ui.Columns((sliderIcon, Ui.Auto), (slider, Ui.Star));
        footer.Padding = new Thickness(12, 4, 12, 8);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(scroller, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(header);
        layout.Children.Add(scroller);
        layout.Children.Add(footer);
        layout.KeyDown += OnKeyDown;
        window.Content = layout;
        _ = LoadImages();
    }

    void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Escape or VirtualKey.Space)
        {
            window.Close();
            e.Handled = true;
        }
    }

    async Task LoadImages()
    {
        var decoded = await Task.WhenAll(Thumbnails.DecodeFull(originalPath, 6000), Thumbnails.DecodeFull(resultPath, 6000));
        var before = decoded[0];
        var after = decoded[1];
        if (before != null)
        {
            original.Source = Thumbnails.ToBitmap(before);
            pixelWidth = Math.Max(1, before.Width);
            pixelHeight = Math.Max(1, before.Height);
        }
        if (after != null)
        {
            result.Source = Thumbnails.ToBitmap(after);
            if (before == null)
            {
                pixelWidth = Math.Max(1, after.Width);
                pixelHeight = Math.Max(1, after.Height);
            }
        }
        Layout();
    }

    void SetZoom(Zoom value)
    {
        zoom = value;
        for (var i = 0; i < zoomButtons.Count; i++) zoomButtons[i].IsChecked = (Zoom)i == zoom;
        Layout();
    }

    void Layout()
    {
        var scale = scroller.XamlRoot?.RasterizationScale ?? 1;
        var available = new Windows.Foundation.Size(Math.Max(1, scroller.ActualWidth), Math.Max(1, scroller.ActualHeight));
        double width, height;
        switch (zoom)
        {
            case Zoom.Fit:
                var factor = Math.Min(Math.Min(available.Width / pixelWidth, available.Height / pixelHeight), 2 / scale);
                width = pixelWidth * factor;
                height = pixelHeight * factor;
                break;
            case Zoom.Actual:
                width = pixelWidth / scale;
                height = pixelHeight / scale;
                break;
            default:
                width = pixelWidth / scale * 2;
                height = pixelHeight / scale * 2;
                break;
        }
        surface.Width = width;
        surface.Height = height;
        original.Width = result.Width = width;
        original.Height = result.Height = height;
        divider.Height = height;
        ApplySplit();
    }

    void ApplySplit()
    {
        var width = surface.Width;
        var height = surface.Height;
        if (double.IsNaN(width) || double.IsNaN(height)) return;
        clip.Rect = new Windows.Foundation.Rect(width * split, 0, Math.Max(0, width * (1 - split)), height);
        divider.Margin = new Thickness(width * split - 1, 0, 0, 0);
        AutomationProperties.SetItemStatus(slider, Formatting.Percent(split));
    }

    void Track(PointerRoutedEventArgs e)
    {
        var x = e.GetCurrentPoint(surface).Position.X;
        split = Math.Clamp(x / Math.Max(1, surface.Width), 0, 1);
        slider.Value = split * 100;
        ApplySplit();
    }
}
