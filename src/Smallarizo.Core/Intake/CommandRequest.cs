namespace Smallarizo.Core;

public sealed record CommandRequest(IReadOnlyList<string> Files, Goal? Goal, double? CustomMB, bool Background);
