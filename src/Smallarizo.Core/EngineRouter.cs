namespace Smallarizo.Core;

public sealed class EngineRouter(IReadOnlyList<ICompressionEngine> engines)
{
    public ICompressionEngine? Engine(ImageKind kind)
    {
        foreach (var engine in engines)
        {
            if (engine.Supports(kind)) return engine;
        }
        return null;
    }

    public static OutputPlan Plan(ImageKind source, Goal goal, ImageTraits traits, OutputPreference preference, Func<ImageKind, bool> canEncode)
    {
        var mailSafe = goal is Goal.Email5MB or Goal.Portal2MB;
        var basePlan = Plan(source, goal, traits);
        switch (preference)
        {
            case OutputPreference.Webp:
                if (mailSafe || !canEncode(ImageKind.Webp)) return basePlan;
                return new OutputPlan(ImageKind.Webp, false, basePlan.DownscaleRetina);
            case OutputPreference.KeepOriginal:
                if (!source.IsRaster() || !canEncode(source)) return basePlan;
                if (source == ImageKind.Png) return new OutputPlan(ImageKind.Png, true, basePlan.DownscaleRetina);
                return new OutputPlan(source, false, basePlan.DownscaleRetina);
            default:
                return basePlan;
        }
    }

    public static OutputPlan Plan(ImageKind source, Goal goal, ImageTraits traits)
    {
        var downscale = traits.IsScreenshot && traits.IsRetina && (goal is Goal.Messenger or Goal.Smallest);
        switch (source)
        {
            case ImageKind.Jpeg:
            case ImageKind.Heic:
                return new OutputPlan(ImageKind.Jpeg, false, downscale);
            case ImageKind.Webp:
                if (goal is Goal.Auto or Goal.Smallest or Goal.CustomSize) return new OutputPlan(ImageKind.Webp, false, downscale);
                return new OutputPlan(traits.HasAlpha ? ImageKind.Webp : ImageKind.Jpeg, false, downscale);
            case ImageKind.Pdf:
                return new OutputPlan(ImageKind.Pdf, false, false);
            case ImageKind.Svg:
                return new OutputPlan(ImageKind.Svg, false, false);
            case ImageKind.Tiff:
            case ImageKind.Bmp:
            case ImageKind.Gif:
            case ImageKind.Avif:
            case ImageKind.Jxl:
                if (traits.HasAlpha || source == ImageKind.Gif) return new OutputPlan(ImageKind.Png, true, downscale);
                return traits.Content == ContentClass.PhotoLike
                    ? new OutputPlan(ImageKind.Jpeg, false, downscale)
                    : new OutputPlan(ImageKind.Png, true, downscale);
            default:
                if (traits.HasAlpha) return new OutputPlan(ImageKind.Png, true, downscale);
                return traits.Content == ContentClass.PhotoLike
                    ? new OutputPlan(ImageKind.Jpeg, false, downscale)
                    : new OutputPlan(ImageKind.Png, true, downscale);
        }
    }

    public static ImageKind OutputKind(ImageKind source, Goal goal, bool hasAlpha, bool isPhotoLike) =>
        Plan(source, goal, new ImageTraits(hasAlpha, isPhotoLike ? ContentClass.PhotoLike : ContentClass.UiText)).Kind;
}
