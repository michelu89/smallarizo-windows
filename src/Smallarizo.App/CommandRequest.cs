using Smallarizo.Core;

namespace Smallarizo.App;

public sealed record CommandRequest(IReadOnlyList<string> Files, Goal? Goal, double? CustomMB, bool Background);
