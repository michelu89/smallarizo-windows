namespace Smallarizo.Core;

public static class CommandLine
{
    static bool TakesValue(string arg) => arg.ToLowerInvariant() is "--ziel" or "--goal" or "-z" or "-g" or "--mb";

    public static IReadOnlyList<string> Absolute(IReadOnlyList<string> args, string directory)
    {
        var result = new List<string>(args.Count);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (TakesValue(arg) && i + 1 < args.Count)
            {
                result.Add(arg);
                result.Add(args[++i]);
            }
            else result.Add(arg.StartsWith("--", StringComparison.Ordinal) ? arg : Path.GetFullPath(arg.Trim('"'), directory));
        }
        return result;
    }

    public static CommandRequest Parse(IReadOnlyList<string> args)
    {
        var files = new List<string>();
        Goal? goal = null;
        double? mb = null;
        var background = false;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "--ziel" or "--goal" or "-z" or "-g" when i + 1 < args.Count:
                    goal = ParseGoal(args[++i]);
                    break;
                case "--mb" when i + 1 < args.Count:
                    if (double.TryParse(args[++i].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && value > 0)
                    {
                        mb = Math.Clamp(value, 0.05, 1000);
                    }
                    break;
                case "--background":
                    background = true;
                    break;
                case "--shrink":
                    break;
                default:
                    if (!arg.StartsWith("--", StringComparison.Ordinal)) files.Add(Path.GetFullPath(arg.Trim('"')));
                    break;
            }
        }
        if (mb != null && (goal is not Goal fixedGoal || GoalSpec.For(fixedGoal).TargetBytes != null)) goal = Goal.CustomSize;
        return new CommandRequest(files, goal, mb, background);
    }

    public static Goal? ParseGoal(string raw) => raw.ToLowerInvariant().Replace("_", "-") switch
    {
        "auto" or "automatisch" or "automatic" => Goal.Auto,
        "email" or "email-5mb" or "mail" or "e-mail" => Goal.Email5MB,
        "portal" or "portal-2mb" => Goal.Portal2MB,
        "messenger" => Goal.Messenger,
        "smallest" or "winzig" or "tiny" or "klein" => Goal.Smallest,
        "custom" or "groesse" or "größe" or "size" or "fit" => Goal.CustomSize,
        var other => GoalExtensions.Parse(other),
    };

    public static bool WantsHelp(IReadOnlyList<string> args) => args.Any(a => a is "--help" or "-h" or "/?");

    public static void PrintHelp()
    {
        Console.WriteLine("Smallarizo – shrink images and PDFs offline");
        Console.WriteLine();
        Console.WriteLine("  Smallarizo.exe [--ziel auto|email-5mb|portal-2mb|messenger|winzig|groesse] [--mb N] FILES…");
        Console.WriteLine("  --mb N        size limit in MB (implies --ziel groesse)");
        Console.WriteLine("  --background  start without showing anything (used at login)");
    }

    public static IReadOnlyList<string> Split(string commandLine)
    {
        var list = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
                continue;
            }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0) list.Add(current.ToString());
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        if (current.Length > 0) list.Add(current.ToString());
        return list;
    }
}
