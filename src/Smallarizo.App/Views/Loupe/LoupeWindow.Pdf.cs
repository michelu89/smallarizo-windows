using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Smallarizo.App;

public sealed partial class LoupeWindow
{
    void BuildPdf()
    {
        var originalImage = new Image { Stretch = Stretch.Uniform };
        var resultImage = new Image { Stretch = Stretch.Uniform };
        var page = 0u;
        var count = 1u;
        var label = Ui.Text("", 13, null, Ui.Secondary, false);
        label.VerticalAlignment = VerticalAlignment.Center;
        var previous = new Button { Content = Ui.Icon("", 12) };
        var next = new Button { Content = Ui.Icon("", 12) };
        AutomationProperties.SetName(previous, L.T("Previous page"));
        AutomationProperties.SetName(next, L.T("Next page"));
        var rendering = 0;
        async Task Render()
        {
            var current = ++rendering;
            var shown = page;
            label.Text = L.T("Page {0} of {1}", shown + 1, count);
            previous.IsEnabled = shown > 0;
            next.IsEnabled = shown + 1 < count;
            var original = SafePage(originalPath, shown);
            var result = SafePage(resultPath, shown);
            var images = await Task.WhenAll(original, result);
            if (current != rendering) return;
            originalImage.Source = images[0];
            resultImage.Source = images[1];
        }
        previous.Click += (_, _) =>
        {
            if (page == 0) return;
            page--;
            _ = Render();
        };
        next.Click += (_, _) =>
        {
            if (page + 1 >= count) return;
            page++;
            _ = Render();
        };
        FrameworkElement Column(string title, Image image)
        {
            var heading = Ui.Text(title, 14, FontWeights.SemiBold, null, false);
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            var view = new ScrollViewer { Content = image, ZoomMode = ZoomMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Ui.Brush("LayerFillColorDefaultBrush") };
            var grid = new Grid { RowSpacing = 4 };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(view, 1);
            grid.Children.Add(heading);
            grid.Children.Add(view);
            return grid;
        }
        var columns = new Grid { ColumnSpacing = 1, Padding = new Thickness(8) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var right = Column(L.T("Result"), resultImage);
        Grid.SetColumn(right, 1);
        columns.Children.Add(Column(L.T("Original"), originalImage));
        columns.Children.Add(right);
        var nav = Ui.Stack(8, Orientation.Horizontal, previous, label, next);
        nav.HorizontalAlignment = HorizontalAlignment.Center;
        nav.Margin = new Thickness(0, 0, 0, 8);
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(nav, 1);
        layout.Children.Add(columns);
        layout.Children.Add(nav);
        layout.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape) window.Close();
            else if (e.Key is VirtualKey.Right or VirtualKey.PageDown && page + 1 < count)
            {
                page++;
                _ = Render();
            }
            else if (e.Key is VirtualKey.Left or VirtualKey.PageUp && page > 0)
            {
                page--;
                _ = Render();
            }
        };
        window.Content = layout;
        _ = Start();
        async Task Start()
        {
            count = Math.Max(1, Math.Min(await Thumbnails.PdfPageCount(originalPath), await Thumbnails.PdfPageCount(resultPath)));
            await Render();
        }
    }

    static async Task<ImageSource?> SafePage(string path, uint index)
    {
        try
        {
            return await Thumbnails.PdfPage(path, 2000, index);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }
}
