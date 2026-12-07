using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed record ItemOffers(bool Compare, bool KeepOriginalFormat, JobResult? BackTo, ResultAlternative? Swap, bool SwapIsBack, long? OverAfterSwap,
    bool Converted = false, bool KeptSmaller = false, long? Target = null)
{
    public static readonly ItemOffers None = new(false, false, null, null, false, null);

    public bool ShowsFormatRow => Converted || KeptSmaller || BackTo != null;
}
