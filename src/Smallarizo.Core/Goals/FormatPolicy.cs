namespace Smallarizo.Core;

public sealed class FormatPolicy(ICodecCapabilities codecs)
{
    public OutputPlan Plan(ImageKind source, Goal goal, ImageTraits traits, OutputPreference preference) =>
        EngineRouter.Plan(source, goal, traits, preference, codecs.CanEncode);

    public bool TriesWebp(Goal goal, OutputPreference preference) =>
        preference == OutputPreference.Webp && EngineRouter.WebpAllowed(goal, codecs.CanEncode);

    public bool KeepsOriginal(ImageKind source, OutputPlan plan) =>
        !codecs.CanEncode(plan.Kind) || (plan.Kind == source && source is ImageKind.Bmp or ImageKind.Gif);

    public bool CanKeepOriginalFormat(JobResult result) =>
        result.PassThrough == null && result.OutputKind != result.SourceKind && result.SourceKind.IsRaster()
        && !KeepsOriginal(result.SourceKind, new OutputPlan(result.SourceKind, false, false));
}
