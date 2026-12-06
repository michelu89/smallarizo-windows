#if SMZ_DIAGNOSTICS
using Microsoft.UI.Xaml;
using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Pdf;

namespace Smallarizo.App;

public static class WebsiteShots
{
    sealed record Samples(string Photo, string Screenshot, string Document);

    public static async Task Run(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var language in new[] { "de-DE", "en-US" })
        {
            L.Initialize(language);
            var code = language[..2];
            var samples = CreateSamples(Path.Combine(folder, "samples-" + code), code == "de");
            await Capture(folder, code, "drop-area", DropArea);
            var finished = await Finished(samples, Path.Combine(folder, "settings-" + code + ".json"));
            await Capture(folder, code, "working", () => Working(samples, finished));
            await Capture(folder, code, "results", () => Task.FromResult(new PanelView(finished).Element));
            var photo = finished.Items.First(i => i.SourcePath == samples.Photo).Result!;
            finished.RequestMerge();
            await Capture(folder, code, "merge", () => Task.FromResult(new PanelView(finished).Element));
            var compare = await LoupeWindow.SnapshotContent(photo);
            compare.Width = 900;
            compare.Height = 600;
            await Snapshots.Render(compare, Path.Combine(folder, $"compare-{code}.png"), ElementTheme.Dark, 924, 1500, 2500);
            File.WriteAllText(Path.Combine(folder, $"labels-{code}.txt"), string.Join('\n',
                L.T("Comparison – {0}", Path.GetFileName(photo.OutputPath)),
                Path.GetFileName(samples.Photo),
                Path.GetFileName(samples.Screenshot),
                Path.GetFileName(samples.Document)));
        }
    }

    static async Task Capture(string folder, string code, string name, Func<Task<FrameworkElement>> build)
    {
        try
        {
            await Snapshots.Render(await build(), Path.Combine(folder, $"{name}-{code}.png"), ElementTheme.Dark, PanelView.ContentWidth + 24, 900);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(folder, $"{name}-{code}.error.txt"), exception.ToString());
        }
    }

    static AppState NewState(string settingsPath)
    {
        if (File.Exists(settingsPath)) File.Delete(settingsPath);
        return new AppState(new AppSettings(settingsPath));
    }

    static Task<FrameworkElement> DropArea()
    {
        var state = NewState(Path.Combine(Path.GetTempPath(), "smz-website-drop.json"));
        state.Send(PanelEvent.HotKey(false));
        return Task.FromResult(new PanelView(state).Element);
    }

    static async Task<FrameworkElement> Working(Samples samples, AppState finished)
    {
        var state = NewState(Path.Combine(Path.GetTempPath(), "smz-website-working.json"));
        state.Send(PanelEventKind.Dropped);
        var photo = finished.Items.First(i => i.SourcePath == samples.Photo);
        state.Items.Add(new FileItem(Guid.NewGuid(), samples.Photo, Goal.Auto) { State = photo.State, Thumbnail = photo.Thumbnail });
        state.Items.Add(new FileItem(Guid.NewGuid(), samples.Document, Goal.Auto) { State = JobState.Running(0.35), Pages = (3, 8), Thumbnail = await Thumbnails.Load(samples.Document, ImageKind.Pdf, 160) });
        state.Items.Add(new FileItem(Guid.NewGuid(), samples.Screenshot, Goal.Auto) { State = JobState.Queued, Thumbnail = await Thumbnails.Load(samples.Screenshot, ImageKind.Png, 160) });
        return new PanelView(state).Element;
    }

    static async Task<AppState> Finished(Samples samples, string settingsPath)
    {
        var state = NewState(settingsPath);
        state.ReceiveExternal(new[] { samples.Photo, samples.Screenshot, samples.Document }, Goal.Auto);
        var started = DateTime.UtcNow;
        while ((state.Items.Count == 0 || state.IsProcessing) && DateTime.UtcNow - started < TimeSpan.FromSeconds(120)) await Task.Delay(100);
        await Task.Delay(1500);
        return state;
    }

    static Samples CreateSamples(string folder, bool german)
    {
        Directory.CreateDirectory(folder);
        var photo = Path.Combine(folder, german ? "Urlaub.jpg" : "Holiday.jpg");
        var screenshot = Path.Combine(folder, german ? "Bildschirmfoto.png" : "Screenshot.png");
        var document = Path.Combine(folder, german ? "Vertrag.pdf" : "Contract.pdf");
        var landscape = Landscape(3000, 2000);
        if (!File.Exists(photo)) File.WriteAllBytes(photo, ImageCodec.Encode(landscape, ImageKind.Jpeg, 0.97, EncodeMetadata.None));
        if (!File.Exists(screenshot)) File.WriteAllBytes(screenshot, ImageCodec.Encode(Interface(2560, 1600, landscape), ImageKind.Png, 1.0, EncodeMetadata.None));
        if (!File.Exists(document))
        {
            var pages = new List<MergeSource>();
            for (var page = 0; page < 8; page++)
            {
                var path = Path.Combine(folder, $"page{page}.png");
                File.WriteAllBytes(path, ImageCodec.Encode(Page(1654, 2339, page), ImageKind.Png, 1.0, EncodeMetadata.None));
                pages.Add(new MergeSource(path, ImageKind.Png));
            }
            PdfMerger.Merge(pages, document);
        }
        return new Samples(photo, screenshot, document);
    }

    static double Noise(double x, double y, int seed)
    {
        static double Hash(int x, int y, int seed)
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF;
        }
        static double Smooth(double t) => t * t * (3 - 2 * t);
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = Smooth(x - ix);
        var fy = Smooth(y - iy);
        var top = Hash(ix, iy, seed) + (Hash(ix + 1, iy, seed) - Hash(ix, iy, seed)) * fx;
        var bottom = Hash(ix, iy + 1, seed) + (Hash(ix + 1, iy + 1, seed) - Hash(ix, iy + 1, seed)) * fx;
        return top + (bottom - top) * fy;
    }

    static double Fractal(double x, double y, int seed, int octaves)
    {
        double sum = 0, amplitude = 0.5, frequency = 1;
        for (var i = 0; i < octaves; i++)
        {
            sum += Noise(x * frequency, y * frequency, seed + i) * amplitude;
            amplitude *= 0.5;
            frequency *= 2;
        }
        return sum;
    }

    static (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    }

    static RgbaImage Landscape(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        var horizon = 0.62;
        (double, double, double) zenith = (38, 52, 120), dusk = (236, 150, 110), glow = (255, 214, 150);
        (double, double, double)[] layers = [(112, 96, 140), (74, 64, 108), (40, 36, 70)];
        double[] baseHeights = [0.50, 0.56, 0.61];
        var ridges = new double[layers.Length, width];
        for (var layer = 0; layer < layers.Length; layer++)
        {
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)width;
                ridges[layer, x] = baseHeights[layer] - 0.16 * Fractal(u * (3 + layer * 2), layer * 7.3, 40 + layer * 10, 6) + 0.04 * layer;
            }
        }
        Parallel.For(0, height, y =>
        {
            var v = y / (double)height;
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)width;
                var sunDistance = Math.Sqrt(Math.Pow((u - 0.66) * 1.5, 2) + Math.Pow(v - 0.47, 2));
                var color = Mix(zenith, dusk, Math.Pow(v / horizon, 1.6));
                color = Mix(color, glow, Math.Max(0, 0.9 - sunDistance * 3.2));
                if (sunDistance < 0.045) color = Mix(color, (255, 244, 220), 1 - sunDistance / 0.045 * 0.3);
                var cloud = Fractal(u * 4, v * 14, 7, 5);
                if (v < horizon - 0.05) color = Mix(color, (250, 200, 190), Math.Max(0, cloud - 0.55) * 1.6);
                for (var layer = 0; layer < layers.Length; layer++)
                {
                    if (v > ridges[layer, x] && v < horizon + 0.02)
                    {
                        var shade = Fractal(u * 30, v * 30, 90 + layer, 4) * 0.25;
                        color = Mix(layers[layer], color, 0.18 * (layers.Length - layer) / layers.Length);
                        color = Mix(color, (20, 18, 40), shade);
                    }
                }
                if (v >= horizon + 0.02)
                {
                    var mirrored = 2 * (horizon + 0.02) - v;
                    var ripple = (Fractal(u * 8, v * 120, 3, 3) - 0.5) * 0.03;
                    var reflected = Mix(zenith, dusk, Math.Pow(Math.Max(0, mirrored + ripple) / horizon, 1.6));
                    var reflectedSun = Math.Max(0, 0.5 - Math.Abs(u - 0.66 + ripple * 2) * 6) * Math.Max(0, 1 - (v - horizon) * 4);
                    color = Mix(Mix(reflected, (20, 24, 60), 0.45 + (v - horizon) * 0.8), glow, reflectedSun);
                }
                var i = (y * width + x) * 4;
                var grain = Noise(x * 0.9, y * 0.9, 5) * 10 - 5;
                pixels[i] = (byte)Math.Clamp(color.Item1 + grain, 0, 255);
                pixels[i + 1] = (byte)Math.Clamp(color.Item2 + grain, 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(color.Item3 + grain, 0, 255);
                pixels[i + 3] = 255;
            }
        });
        return new RgbaImage(width, height, pixels);
    }

    static void Fill(byte[] pixels, int width, int left, int top, int w, int h, (int R, int G, int B) color)
    {
        for (var y = Math.Max(0, top); y < top + h; y++)
        {
            for (var x = Math.Max(0, left); x < Math.Min(width, left + w); x++)
            {
                var i = (y * width + x) * 4;
                if (i + 3 >= pixels.Length) return;
                pixels[i] = (byte)color.R;
                pixels[i + 1] = (byte)color.G;
                pixels[i + 2] = (byte)color.B;
                pixels[i + 3] = 255;
            }
        }
    }

    static void Copy(byte[] pixels, int width, int left, int top, int w, int h, RgbaImage source, int sourceLeft, int sourceTop)
    {
        for (var y = 0; y < h; y++)
        {
            Array.Copy(source.Pixels, ((sourceTop + y) * source.Width + sourceLeft) * 4, pixels, ((top + y) * width + left) * 4, w * 4);
        }
    }

    static RgbaImage Interface(int width, int height, RgbaImage photo)
    {
        var pixels = new byte[width * height * 4];
        Fill(pixels, width, 0, 0, width, height, (246, 247, 250));
        Fill(pixels, width, 0, 0, 420, height, (232, 234, 242));
        Fill(pixels, width, 0, 0, width, 96, (255, 255, 255));
        Fill(pixels, width, 40, 30, 240, 36, (75, 79, 224));
        for (var row = 0; row < 9; row++) Fill(pixels, width, 40, 160 + row * 80, 300 - (row % 3) * 60, 28, row == 1 ? (75, 79, 224) : (150, 154, 170));
        for (var card = 0; card < 6; card++)
        {
            var left = 500 + card % 3 * 680;
            var top = 180 + card / 3 * 660;
            Fill(pixels, width, left, top, 620, 600, (255, 255, 255));
            Copy(pixels, width, left + 40, top + 40, 540, 300, photo, 300 + card * 380, 700 + card % 2 * 300);
            Fill(pixels, width, left + 40, top + 380, 420, 32, (40, 42, 60));
            Fill(pixels, width, left + 40, top + 440, 520, 22, (150, 154, 170));
            Fill(pixels, width, left + 40, top + 480, 360, 22, (150, 154, 170));
            Fill(pixels, width, left + 40, top + 530, 160, 40, (75, 79, 224));
        }
        return new RgbaImage(width, height, pixels);
    }

    static RgbaImage Page(int width, int height, int number)
    {
        var pixels = new byte[width * height * 4];
        var random = new Random(100 + number);
        Fill(pixels, width, 0, 0, width, height, (252, 251, 248));
        Fill(pixels, width, 160, 180, 700, 56, (30, 32, 48));
        Fill(pixels, width, 160, 270, 420, 30, (120, 124, 140));
        var y = 380;
        while (y < height - 260)
        {
            if (random.Next(9) == 0)
            {
                y += 40;
                Fill(pixels, width, 160, y, 520, 36, (30, 32, 48));
                y += 80;
                continue;
            }
            var length = random.Next(9) == 0 ? random.Next(300, 900) : random.Next(1200, 1334);
            Fill(pixels, width, 160, y, length, 22, (70, 72, 88));
            y += 46;
        }
        Fill(pixels, width, 160, height - 200, 300, 4, (70, 72, 88));
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var grain = random.Next(-6, 7);
            pixels[i] = (byte)Math.Clamp(pixels[i] + grain, 0, 255);
            pixels[i + 1] = (byte)Math.Clamp(pixels[i + 1] + grain, 0, 255);
            pixels[i + 2] = (byte)Math.Clamp(pixels[i + 2] + grain, 0, 255);
        }
        return new RgbaImage(width, height, pixels);
    }
}
#endif
