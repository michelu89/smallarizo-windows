namespace Smallarizo.Core;

public readonly record struct TargetSizeOption(TargetSizeChoice Choice, long Bytes)
{
    public bool IsCustom => Choice == TargetSizeChoice.Custom;
}
