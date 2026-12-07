using Smallarizo.Core;

namespace Smallarizo.Sessions;

public interface ISessionSettings
{
    SaveMode SaveMode { get; }
    string? OutputFolder { get; set; }
    long TargetBytes { get; }
    OutputPreference OutputPreference { get; }

    void AddSavings(long bytes);
}
