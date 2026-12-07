namespace Smallarizo.Sessions.Tests;

sealed class TestSettings : ISessionSettings
{
    public SaveMode SaveMode { get; set; } = SaveMode.TemporaryOnly;
    public string? OutputFolder { get; set; }
    public long TargetBytes { get; set; } = 1_000_000;
    public OutputPreference OutputPreference { get; set; } = OutputPreference.Automatic;
    public long Savings { get; private set; }

    public void AddSavings(long bytes) => Savings += bytes;
}

sealed class FakeProbe : IMediaProbe
{
    public ProbeResult ProbeImage(string path, ImageKind kind) => new(true, 100, 100);

    public bool IsReadablePdf(string path) => true;
}

sealed class FakeEngine : ICompressionEngine
{
    int calls;

    public int Calls => calls;
    public string? LastPassword { get; private set; }
    public OutputPreference LastPreference { get; private set; }
    public long? LastBudget { get; private set; }
    public TimeSpan Delay { get; set; }
    public List<string?> Passwords { get; } = [];
    public QualityLevel TinyLevel { get; set; } = QualityLevel.NoVisibleDifference;
    public bool Fail { get; set; }

    public bool Supports(ImageKind kind) => kind.IsRaster();

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        Interlocked.Increment(ref calls);
        LastPreference = job.OutputPreference;
        LastBudget = job.ByteBudget;
        lock (Passwords) Passwords.Add(job.Password);
        if (Path.GetFileName(job.SourcePath).StartsWith("locked", StringComparison.Ordinal))
        {
            if (job.Password == null) throw new CompressionException(CompressionError.PasswordRequired);
            LastPassword = job.Password;
        }
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellation);
        if (Fail) throw new CompressionException(CompressionError.EncodingFailed);
        var data = await File.ReadAllBytesAsync(job.SourcePath, cancellation);
        progress(1);
        if (job.Goal == Goal.Smallest) return new CompressionOutput(data[..(data.Length / 4)], ImageKind.Jpeg, level: TinyLevel);
        return new CompressionOutput(data[..(data.Length / 2)], ImageKind.Jpeg, level: QualityLevel.NoVisibleDifference);
    }
}

sealed class FakeMail : IMailComposer
{
    public MailOutcome Outcome { get; set; } = MailOutcome.Composed;
    public List<(IReadOnlyList<string> Files, string? Recipient)> Calls { get; } = [];

    public Task<MailOutcome> Compose(IReadOnlyList<string> files, string? recipient)
    {
        Calls.Add((files, recipient));
        return Task.FromResult(Outcome);
    }
}
