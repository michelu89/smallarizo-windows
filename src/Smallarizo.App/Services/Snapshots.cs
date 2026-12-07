#if SMZ_DIAGNOSTICS
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Smallarizo.Core;
using Smallarizo.Shell;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Smallarizo.App;

public static class Snapshots
{
    public static async Task Run(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var language in new[] { "en-US", "de-DE" })
        {
            L.Initialize(language);
            foreach (var theme in new[] { ElementTheme.Light, ElementTheme.Dark })
            {
                var suffix = $"{language[..2]}-{theme.ToString().ToLowerInvariant()}";
                foreach (var (name, build) in Scenes())
                {
                    try
                    {
                        await Render(build(), Path.Combine(folder, $"{name}-{suffix}.png"), theme, name.StartsWith("settings", StringComparison.Ordinal) || name == "licenses" ? 600 : 344);
                    }
                    catch (Exception exception)
                    {
                        File.WriteAllText(Path.Combine(folder, $"{name}-{suffix}.error.txt"), exception.ToString());
                    }
                }
            }
        }
    }

    static AppState NewState()
    {
        var settings = new AppSettings(Path.Combine(Path.GetTempPath(), "smz-snapshot-settings.json"));
        return new AppState(settings);
    }

    static JobResult Result(string name, ImageKind source, ImageKind output, long before, long after, QualityLevel level, bool alternative = false) => new()
    {
        JobId = Guid.NewGuid(),
        SourcePath = @"C:\Users\Example\Pictures\" + name + "." + source.PreferredExtension(),
        OutputPath = @"C:\Temp\Smallarizo\Results\" + name + "." + output.PreferredExtension(),
        SourceKind = source,
        OutputKind = output,
        OriginalBytes = before,
        OutputBytes = after,
        Level = level,
        Alternative = alternative ? new ResultAlternative(@"C:\Temp\alt.jpg", output, after * 2, QualityLevel.NoVisibleDifference) : null,
    };

    static (string, Func<FrameworkElement>) Scene(string name, Func<FrameworkElement> build) => (name, build);

    static IEnumerable<(string, Func<FrameworkElement>)> Scenes()
    {
        yield return Scene("drop", () =>
        {
            var state = NewState();
            state.Send(PanelEvent.HotKey(false));
            return new PanelView(state).Element;
        });
        yield return Scene("goal", () =>
        {
            var state = NewState();
            state.AskForGoal(new[] { @"C:\a.jpg", @"C:\b.png", @"C:\c.pdf" });
            return new PanelView(state).Element;
        });
        yield return Scene("working", () =>
        {
            var state = NewState();
            state.Send(PanelEventKind.Dropped);
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\IMG_2041.HEIC", Goal.Auto) { State = JobState.Running(0.4) });
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\Scan.pdf", Goal.Auto) { State = JobState.Queued, Pages = (3, 12) });
            return new PanelView(state).Element;
        });
        yield return Scene("results", () =>
        {
            var state = NewState();
            state.Send(PanelEventKind.Dropped);
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\Holiday.heic", Goal.Smallest) { State = JobState.Finished(Result("Holiday", ImageKind.Heic, ImageKind.Jpeg, 4_812_000, 912_000, QualityLevel.SlightlyVisible, true)) });
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\Logo.png", Goal.Smallest) { State = JobState.Finished(Result("Logo", ImageKind.Png, ImageKind.Png, 820_000, 210_000, QualityLevel.Lossless)) });
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\Locked.pdf", Goal.Smallest) { State = JobState.Failed(CompressionError.PasswordRequired) });
            state.Send(PanelEvent.JobsFinished(true));
            return new PanelView(state).Element;
        });
        yield return Scene("single", () =>
        {
            var state = NewState();
            state.Send(PanelEventKind.Dropped);
            state.AddPreviewItem(new FileItem(Guid.NewGuid(), @"C:\Photo.tiff", Goal.Auto) { State = JobState.Finished(Result("Photo", ImageKind.Tiff, ImageKind.Jpeg, 24_000_000, 2_400_000, QualityLevel.NoVisibleDifference)) });
            state.Notice = L.T("Sharing is not possible right now – please drag the result out.");
            state.Send(PanelEvent.JobsFinished(true));
            return new PanelView(state).Element;
        });
        for (var page = 0; page < 3; page++)
        {
            var index = page;
            yield return ($"settings{index}", () => new SettingsWindow(NewState(), () => { }).Page(index));
        }
        yield return Scene("licenses", () =>
        {
            var content = new LicensesWindow().TakeContent();
            content.Height = 600;
            return content;
        });
        yield return Scene("tray", () =>
        {
            var state = NewState();
            var view = new PanelView(state, true);
            var stack = Ui.Stack(12);
            stack.Children.Add(Ui.Text("Smallarizo", 15, Microsoft.UI.Text.FontWeights.SemiBold));
            stack.Children.Add(PickButtons.Row(() => { }, () => { }));
            stack.Children.Add(Ui.Caption(L.T("Or simply drag images and PDFs to the handle at the screen edge.")));
            stack.Children.Add(new Expander { Header = L.T("History (24 hours)"), HorizontalAlignment = HorizontalAlignment.Stretch });
            _ = view;
            return stack;
        });
    }

    public static async Task Render(FrameworkElement element, string path, ElementTheme theme, double width, int windowHeight = 2600, int settle = 400)
    {
        var host = new Grid
        {
            Width = width,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(12),
            RequestedTheme = theme,
            Background = Ui.Solid(theme == ElementTheme.Dark ? Windows.UI.Color.FromArgb(255, 0x2B, 0x2B, 0x2B) : Windows.UI.Color.FromArgb(255, 0xF3, 0xF3, 0xF3)),
            Children = { element },
        };
        var window = new Window { Content = host };
        var handle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);
        ShellActions.MakeToolWindow(handle, false, true);
        window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(-32000, -32000, (int)width + 40, windowHeight));
        ShellActions.ShowWithoutActivating(handle, false);
        await Task.Delay(settle);
        host.UpdateLayout();
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(host);
        var pixels = await bitmap.GetPixelsAsync();
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        var scale = host.XamlRoot?.RasterizationScale ?? 1;
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96 * scale, 96 * scale, pixels.ToArray());
        await encoder.FlushAsync();
        stream.Seek(0);
        var bytes = new byte[stream.Size];
        await stream.ReadAsync(bytes.AsBuffer(), (uint)stream.Size, InputStreamOptions.None);
        await File.WriteAllBytesAsync(path, bytes);
        window.Close();
    }
}
#endif
