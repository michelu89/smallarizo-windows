using Smallarizo.Tools;

return args.FirstOrDefault() switch
{
    "strings" when args.Length >= 4 => StringsCommand.Run(args[1], args[2], args[3]),
    "licenses" when args.Length >= 3 => LicensesCommand.Run(args[1], args[2]),
    "trayicons" when args.Length >= 2 => TrayIconCommand.Run(args[1]),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("usage:");
    Console.Error.WriteLine("  smz-tools strings <mac-repo> <overlay.json> <out-strings-dir>");
    Console.Error.WriteLine("  smz-tools licenses <repo-root> <out.json>");
    Console.Error.WriteLine("  smz-tools trayicons <out-dir>");
    return 2;
}
