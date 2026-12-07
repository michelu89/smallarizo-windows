namespace Smallarizo.Storage.Tests;

public sealed class InboxAreaTests : IDisposable
{
    readonly InboxArea inbox = new(Path.Combine(Path.GetTempPath(), "SmzInbox", Guid.NewGuid().ToString()));

    public void Dispose()
    {
        if (Directory.Exists(inbox.Root)) Directory.Delete(inbox.Root, true);
    }

    static byte[] Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    [Fact]
    public void EveryImportGetsItsOwnFolder()
    {
        var a = inbox.Import("a.png", Png)!;
        var b = inbox.Import("a.png", Png)!;

        Assert.NotEqual(Path.GetDirectoryName(a), Path.GetDirectoryName(b));
        Assert.Equal("a.png", Path.GetFileName(b));
    }

    [Fact]
    public void ReleasingOneLeavesTheOthers()
    {
        var a = inbox.Import("a.png", Png)!;
        var b = inbox.Import("b.png", Png)!;

        Assert.True(inbox.Release(a));

        Assert.False(Directory.Exists(Path.GetDirectoryName(a)));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public async Task AFailedImportLeavesNothingBehind()
    {
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere.png");

        await Assert.ThrowsAsync<IOException>(() => inbox.ImportAll(
        [
            () => Task.FromResult(inbox.Import("a.png", Png)),
            () => Task.FromResult<string?>(outside),
            () => throw new IOException("gone"),
        ]));

        Assert.Empty(Directory.EnumerateFileSystemEntries(inbox.Root));
    }

    [Fact]
    public async Task AFailedCopyLeavesNoFolder()
    {
        await Assert.ThrowsAsync<IOException>(() => inbox.CopyInto(slot =>
        {
            File.WriteAllBytes(Path.Combine(slot, "part.png"), [1]);
            throw new IOException("gone");
        }));

        Assert.Empty(Directory.EnumerateFileSystemEntries(inbox.Root));
    }

    [Fact]
    public async Task ASuccessfulImportKeepsEveryCopy()
    {
        var paths = await inbox.ImportAll([() => Task.FromResult(inbox.Import("a.png", Png)), () => Task.FromResult(inbox.Import("b.png", Png))]);

        Assert.Equal(2, paths.Count);
        Assert.All(paths, path => Assert.True(File.Exists(path)));
    }

    [Fact]
    public void RemovingAllEmptiesTheInbox()
    {
        var a = inbox.Import("a.png", Png)!;
        var b = inbox.Import("b.png", Png)!;

        Assert.Equal(2, inbox.RemoveAll());

        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
    }

    [Fact]
    public void UnsafeOrUnknownNamesAreRefusedOrCleaned()
    {
        Assert.Null(inbox.Import("notes.txt", [1]));
        Assert.Equal("a_b.png", Path.GetFileName(inbox.Import("a?b.png", Png)));
        Assert.False(inbox.Release(Path.Combine(Path.GetTempPath(), "elsewhere.png")));
    }

    [Fact]
    public void PastedBytesAreNamedByTheirRealKind()
    {
        var path = inbox.ImportImage(Png, extension => "Pasted" + extension);

        Assert.Equal("Pasted.png", Path.GetFileName(path));
        Assert.Null(inbox.ImportImage([1, 2, 3], extension => "x" + extension));
    }
}
