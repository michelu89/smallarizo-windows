namespace Smallarizo.App;

public sealed class LicenseSection
{
    public string Kind { get; set; } = "";
    public string? Detail { get; set; }
    public string Text { get; set; } = "";

    public string Title => Kind switch
    {
        "acknowledgement" => L.T("Required notice"),
        "notice" => L.T("Notice (NOTICE)"),
        "patents" => L.T("Patents (PATENTS)"),
        "bundled" => L.T("Bundled library {0}", Detail ?? ""),
        _ => Detail != null ? L.T("License ({0})", Detail) : L.T("License"),
    };
}
