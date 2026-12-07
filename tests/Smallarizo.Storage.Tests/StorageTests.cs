using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Smallarizo.Imaging.Svg;
using Smallarizo.Imaging.Tests;
using Smallarizo.Pdf.Tests;

namespace Smallarizo.Storage.Tests;

public sealed class SafeWriterTests : IDisposable
{
    readonly string root = TestImages.Folder("SafeWriter");
    readonly string outFolder;

    public SafeWriterTests()
    {
        outFolder = Path.Combine(root, "Results");
        Directory.CreateDirectory(outFolder);
    }

    public void Dispose() => Directory.Delete(root, true);

    string Photo(string name, string? folder = null) => TestImages.WriteJpeg(Path.Combine(folder ?? root, name), TestImages.Photo(64, 48));

    string[] Leftovers() => Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Where(n => n!.StartsWith(".smallarizo-")).ToArray()!;

    HashSet<string> Contents() => Directory.GetFileSystemEntries(root).Select(p => Path.GetFileName(p)!).ToHashSet();

    [Fact]
    public void ADamagedResultIsNotSavedAndLeavesNothingBehind()
    {
        var source = Photo("a.jpg");
        var original = File.ReadAllBytes(source);
        var result = Path.Combine(outFolder, "a.jpg");
        File.WriteAllBytes(result, Enumerable.Range(0, 4000).Select(i => (byte)(i % 251)).ToArray());
        var before = Contents();
        Assert.Equal(SafeSaveError.ResultInvalid, Assert.Throws<SafeSaveException>(() => OriginalWriter.SaveNextToOriginal(result, source, ImageKind.Jpeg)).Error);
        Assert.Equal(SafeSaveError.ResultInvalid, Assert.Throws<SafeSaveException>(() => OriginalWriter.SaveToFolder(result, root, source, ImageKind.Jpeg)).Error);
        Assert.Equal(before, Contents());
        Assert.Equal(original, File.ReadAllBytes(source));
    }

    [Fact]
    public void AnEmptyResultIsNotSaved()
    {
        var source = Photo("b.jpg");
        var result = Path.Combine(outFolder, "b.jpg");
        File.WriteAllBytes(result, []);
        var before = Contents();
        Assert.Equal(SafeSaveError.ResultInvalid, Assert.Throws<SafeSaveException>(() => OriginalWriter.SaveNextToOriginal(result, source, ImageKind.Jpeg)).Error);
        Assert.Equal(before, Contents());
    }

    [Fact]
    public void APdfWhosePageCountDiffersFromTheOriginalIsNotSaved()
    {
        var source = TestPdfs.Write(Path.Combine(root, "doc.pdf"), 3, 200);
        var result = TestPdfs.Write(Path.Combine(outFolder, "doc.pdf"), 2, 200);
        var before = Contents();
        Assert.Equal(SafeSaveError.ResultInvalid, Assert.Throws<SafeSaveException>(() => OriginalWriter.SaveNextToOriginal(result, source, ImageKind.Pdf)).Error);
        Assert.Equal(before, Contents());
        var matching = TestPdfs.Write(Path.Combine(outFolder, "ok.pdf"), 3, 100);
        var saved = OriginalWriter.SaveNextToOriginal(matching, source, ImageKind.Pdf, suffix: "-small");
        Assert.Equal("doc-small.pdf", Path.GetFileName(saved));
    }

    [Fact]
    public void ExistingFilesAreNeverOverwritten()
    {
        var source = Photo("f.jpg");
        var existing = Path.Combine(root, "f-klein.jpg");
        File.WriteAllText(existing, "mine");
        var good = Photo("f.jpg", outFolder);
        var saved = OriginalWriter.SaveNextToOriginal(good, source, ImageKind.Jpeg, suffix: "-klein");
        Assert.Equal("f-klein 2.jpg", Path.GetFileName(saved));
        Assert.Equal(File.ReadAllBytes(good), File.ReadAllBytes(saved));
        Assert.Equal("mine", File.ReadAllText(existing));
        Assert.Equal("f 2.jpg", Path.GetFileName(OriginalWriter.SaveToFolder(good, root, source, ImageKind.Jpeg)));
        Assert.Empty(Leftovers());
        Assert.Equal(0, (int)(File.GetAttributes(saved) & FileAttributes.Hidden));
    }

    [Fact]
    public void IfTheFolderCannotBeWrittenNothingIsLeftBehind()
    {
        var source = Photo("g.jpg");
        var locked = Directory.CreateDirectory(Path.Combine(root, "Locked"));
        var user = WindowsIdentity.GetCurrent().User!;
        var deny = new FileSystemAccessRule(user, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var security = locked.GetAccessControl();
        security.AddAccessRule(deny);
        locked.SetAccessControl(security);
        try
        {
            var good = Photo("g.jpg", outFolder);
            Assert.Equal(SafeSaveError.WriteFailed, Assert.Throws<SafeSaveException>(() => OriginalWriter.SaveToFolder(good, locked.FullName, source, ImageKind.Jpeg)).Error);
            Assert.Empty(Directory.GetFileSystemEntries(locked.FullName));
        }
        finally
        {
            security.RemoveAccessRule(deny);
            locked.SetAccessControl(security);
        }
    }

    [Fact]
    public void SvgResultsMustBeWellFormedSvg()
    {
        var good = Path.Combine(root, "g.svg");
        File.WriteAllText(good, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1 1\"/>");
        var bad = Path.Combine(root, "h.svg");
        File.WriteAllText(bad, "<svg><g></svg>");
        Assert.True(ResultVerifier.IsValid(good, ImageKind.Svg, good, good));
        Assert.False(ResultVerifier.IsValid(bad, ImageKind.Svg, bad, bad));
    }

    [Fact]
    public void TheMarkOfTheWebIsCarriedToTheResult()
    {
        var source = Photo("web.jpg");
        var zone = "[ZoneTransfer]\r\nZoneId=3\r\n";
        File.WriteAllText(source + ":Zone.Identifier", zone);
        var good = Photo("web.jpg", outFolder);
        var saved = OriginalWriter.SaveNextToOriginal(good, source, ImageKind.Jpeg, suffix: "-small");
        Assert.Equal(zone, File.ReadAllText(saved + ":Zone.Identifier"));
        var plain = Photo("plain.jpg");
        var other = OriginalWriter.SaveNextToOriginal(good, plain, ImageKind.Jpeg, suffix: "-small");
        Assert.False(File.Exists(other + ":Zone.Identifier"));
    }
}

public sealed class StorageTests
{
    [Fact]
    public void FileNames()
    {
        Assert.Equal("IMG_1.jpg", ResultStore.FileName(@"C:\x\IMG_1.HEIC", ImageKind.Jpeg));
        Assert.Equal("Photo.JPG", ResultStore.FileName(@"C:\x\Photo.JPG", ImageKind.Jpeg));
        Assert.Equal("shot.jpg", ResultStore.FileName(@"C:\x\shot.png", ImageKind.Jpeg));
        Assert.Equal("a.b.jpeg", ResultStore.FileName(@"C:\x\a.b.jpeg", ImageKind.Jpeg));
        Assert.Equal("noext.png", ResultStore.FileName(@"C:\x\noext", ImageKind.Png));
    }

    [Fact]
    public void WritesIntoAFreshGuidFolder()
    {
        var root = TestImages.Folder("Store");
        var store = new ResultStore(root);
        var first = store.Store([1, 2, 3], @"C:\x\a.png", ImageKind.Png);
        var second = store.Store([4], @"C:\y\a.png", ImageKind.Png);
        Assert.NotEqual(first, second);
        Assert.Equal("a.png", Path.GetFileName(first));
        Assert.True(Guid.TryParse(Path.GetFileName(Path.GetDirectoryName(first)), out _));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(first));
        Directory.Delete(root, true);
    }

    [Fact]
    public void CleanupRemovesResultsOlderThan24HoursOnly()
    {
        var root = TestImages.Folder("Cleanup");
        var store = new ResultStore(root);
        var old = Path.GetDirectoryName(store.Store([1], @"C:\x\old.jpg", ImageKind.Jpeg))!;
        var fresh = Path.GetDirectoryName(store.Store([2], @"C:\x\new.jpg", ImageKind.Jpeg))!;
        Directory.SetCreationTimeUtc(old, DateTime.UtcNow.AddHours(-25));
        Assert.Equal(1, Cleanup.RemoveResults(root));
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(fresh));
        Assert.Equal(1, Cleanup.RemoveAllResults(root));
        Directory.Delete(root, true);
    }

    [Fact]
    public void SiblingNamesGetTheSuffixAndNeverOverwrite()
    {
        var folder = TestImages.Folder("Sibling");
        var source = Path.Combine(folder, "Photo.HEIC");
        Assert.Equal("Photo-klein.jpg", Path.GetFileName(OriginalWriter.SiblingPath(source, ImageKind.Jpeg, "-klein")));
        File.WriteAllBytes(Path.Combine(folder, "Photo-klein.jpg"), [1]);
        Assert.Equal("Photo-klein 2.jpg", Path.GetFileName(OriginalWriter.SiblingPath(source, ImageKind.Jpeg, "-klein")));
        Assert.Equal("-klein", OriginalWriter.Suffix("de-DE"));
        Assert.Equal("-small", OriginalWriter.Suffix("en-US"));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void SaveNextToOriginalCopiesTheResultAndKeepsTheOriginal()
    {
        var folder = TestImages.Folder("SaveNext");
        var source = Path.Combine(folder, "a.png");
        File.WriteAllBytes(source, [1, 2, 3]);
        Directory.CreateDirectory(Path.Combine(folder, "out"));
        var result = TestImages.WritePng(Path.Combine(folder, "out", "result.png"), TestImages.Graphic(40, 30));
        var saved = OriginalWriter.SaveNextToOriginal(result, source, ImageKind.Png, suffix: "-small");
        Assert.Equal("a-small.png", Path.GetFileName(saved));
        Assert.Equal(File.ReadAllBytes(result), File.ReadAllBytes(saved));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(source));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void HistoryKeeps24HoursAndDropsMissingFiles()
    {
        var folder = TestImages.Folder("History");
        var store = new HistoryStore(Path.Combine(folder, "h.json"));
        var output = Path.Combine(folder, "out.jpg");
        File.WriteAllBytes(output, [1]);
        JobResult Result(string path) => new()
        {
            JobId = Guid.NewGuid(), SourcePath = @"C:\x\in.jpg", OutputPath = path, OutputKind = ImageKind.Jpeg, OriginalBytes = 10,
            OutputBytes = 5, SourceKind = ImageKind.Jpeg,
        };
        store.Add([
            HistoryEntry.From(Result(output), Goal.Auto),
            HistoryEntry.From(Result(output), Goal.Auto, DateTimeOffset.Now.AddHours(-25)),
            HistoryEntry.From(Result(Path.Combine(folder, "gone.jpg")), Goal.Auto),
        ]);
        Assert.Single(store.Entries());
        store.Flush();
        Assert.Single(new HistoryStore(store.FilePath).Entries());
        Assert.Equal("auto", new HistoryStore(store.FilePath).Entries()[0].PresetId);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void ResultsAreCappedByTotalSizeOldestFirst()
    {
        var root = TestImages.Folder("Cap");
        var store = new ResultStore(root);
        var folders = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var folder = Path.GetDirectoryName(store.Store(new byte[100_000], $@"C:\x\{index}.jpg", ImageKind.Jpeg))!;
            Directory.SetCreationTimeUtc(folder, DateTime.UtcNow.AddMinutes(index - 10));
            folders.Add(folder);
        }
        Assert.True(Cleanup.EnforceSizeCap(root, 250_000) >= 1);
        Assert.False(Directory.Exists(folders[0]));
        Assert.True(Directory.Exists(folders[2]));
        Directory.Delete(root, true);
    }

    [Fact]
    public void SizeCapKeepsResultsThatAreStillShown()
    {
        var root = TestImages.Folder("CapKeep");
        var store = new ResultStore(root);
        var files = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var file = store.Store(new byte[100_000], $@"C:\x\{index}.jpg", ImageKind.Jpeg);
            Directory.SetCreationTimeUtc(Path.GetDirectoryName(file)!, DateTime.UtcNow.AddMinutes(index - 10));
            files.Add(file);
        }

        Cleanup.EnforceSizeCap(root, 250_000, [files[0]]);

        Assert.True(File.Exists(files[0]));
        Assert.False(File.Exists(files[1]));
        Directory.Delete(root, true);
    }

    [Fact]
    public void SizeCapSparesCopiesThatAreStillBeingTakenIn()
    {
        var root = TestImages.Folder("CapSpare");
        var store = new ResultStore(root);
        var files = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var file = store.Store(new byte[100_000], $@"C:\x\{index}.jpg", ImageKind.Jpeg);
            Directory.SetCreationTimeUtc(Path.GetDirectoryName(file)!, DateTime.UtcNow.AddMinutes(index == 0 ? -30 : -1));
            files.Add(file);
        }

        Cleanup.EnforceSizeCap(root, 150_000, spareNewerThan: TimeSpan.FromMinutes(10));

        Assert.False(File.Exists(files[0]));
        Assert.True(File.Exists(files[1]));
        Assert.True(File.Exists(files[2]));
        Directory.Delete(root, true);
    }

    [Fact]
    public void DiskSpaceIsAvailableForASmallBatch()
    {
        Assert.NotNull(DiskSpace.AvailableBytes());
        Assert.True(DiskSpace.HasRoom(1_000));
    }

    [Fact]
    public void RemovingAResultDeletesItsTemporaryFileAndFolder()
    {
        var root = TestImages.Folder("Remove");
        var store = new ResultStore(root);
        var path = store.Store([1, 2], @"C:\x\a.jpg", ImageKind.Jpeg);
        Assert.True(store.Remove(path));
        Assert.False(File.Exists(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
        var outside = Path.Combine(Path.GetDirectoryName(root)!, "keep.txt");
        File.WriteAllBytes(outside, [1]);
        Assert.False(store.Remove(outside));
        Assert.True(File.Exists(outside));
        File.Delete(outside);
        Directory.Delete(root, true);
    }

    [Fact]
    public void ShrinkingIsOfferedOnlyAbove5MB()
    {
        Assert.False(MailSizePolicy.ShouldOfferShrinking(4_900_000));
        Assert.False(MailSizePolicy.ShouldOfferShrinking(5_000_000));
        Assert.True(MailSizePolicy.ShouldOfferShrinking(5_000_001));
        Assert.True(MailSizePolicy.ShouldOfferShrinking(12_300_000));
    }

    [Fact]
    public void ResultsGoIntoTheChosenFolderWithTheOriginalNameAndNeverOverwrite()
    {
        var root = TestImages.Folder("SaveFolder");
        var target = Directory.CreateDirectory(Path.Combine(root, "Output")).FullName;
        var result = TestImages.WriteJpeg(Path.Combine(root, "r.jpg"), TestImages.Photo(40, 30));
        var source = @"C:\x\Holiday.HEIC";
        Assert.Equal("Holiday.jpg", Path.GetFileName(OriginalWriter.SaveToFolder(result, target, source, ImageKind.Jpeg)));
        var second = OriginalWriter.SaveToFolder(result, target, source, ImageKind.Jpeg);
        Assert.Equal("Holiday 2.jpg", Path.GetFileName(second));
        Assert.Equal(File.ReadAllBytes(result), File.ReadAllBytes(second));
        Directory.Delete(root, true);
    }
}

public sealed class OriginalsUntouchedTests
{
    static Dictionary<string, string> Fingerprint(IEnumerable<string> paths) =>
        paths.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));

    [Fact]
    public async Task EveryOriginalIsByteIdenticalAfterAllFlows()
    {
        var folder = TestImages.Folder("Untouched");
        var originals = new List<string>
        {
            TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(1600, 1200), exif: TestImages.GpsExif()),
            TestImages.WritePng(Path.Combine(folder, "photo.png"), TestImages.Photo(900, 600)),
            TestImages.WritePng(Path.Combine(folder, "graphic.png"), TestImages.Graphic(900, 600)),
            TestImages.WritePng(Path.Combine(folder, "alpha.png"), TestImages.Photo(500, 500, alpha: true)),
            TestImages.WriteRetinaScreenshot(Path.Combine(folder, "screenshot.png"), TestImages.UiScreenshot(1440, 900)),
            TestImages.WriteSixteenBitPng(Path.Combine(folder, "deep.png"), TestImages.Photo(600, 400)),
            TestImages.WriteJpeg(Path.Combine(folder, "small.jpg"), TestImages.Photo(400, 300), 0.3),
            TestImages.Write(Path.Combine(folder, "photo.tiff"), TestImages.Photo(800, 600), ImageKind.Tiff),
            TestImages.Write(Path.Combine(folder, "graphic.bmp"), TestImages.Graphic(600, 400), ImageKind.Bmp),
            TestImages.Write(Path.Combine(folder, "still.gif"), TestImages.Graphic(400, 300), ImageKind.Gif),
            TestPdfs.Write(Path.Combine(folder, "doc.pdf"), 2, 1800),
        };
        var webp = Path.Combine(folder, "photo.webp");
        File.WriteAllBytes(webp, ImageCodec.EncodeWebp(TestImages.Photo(1200, 900), 1));
        originals.Add(webp);
        var svg = Path.Combine(folder, "drawing.svg");
        File.WriteAllText(svg, """
            <?xml version="1.0" encoding="UTF-8"?>
            <!-- exported -->
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" viewBox="0 0 120 80">
              <metadata>generator</metadata>
              <g inkscape:label="Layer 1">
                <rect x="4.000000001" y="4.000000001" width="112.00000001" height="72.00000001" rx="12.123456" fill="#3A7BFD"/>
                <path d="M 20.123456789,20.987654321 L 100.111111111,20.222222222 L 60.333333333,60.444444444 Z" fill="#ffffff"/>
              </g>
            </svg>
            """);
        originals.Add(svg);
        foreach (var path in originals) File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        var before = Fingerprint(originals);
        var output = Directory.CreateDirectory(Path.Combine(folder, "Output")).FullName;
        var store = new ResultStore(Path.Combine(folder, ".results"));
        ICompressionEngine[] engines = [new ImageEngine(), new PdfEngine(), new SvgEngine()];
        var intake = new FileIntake(new ImageProbe(PdfPreflight.IsReadable)).Resolve([folder]);
        Assert.Equal(originals.Count, intake.Items.Count);
        foreach (var goal in new[] { Goal.Auto, Goal.Smallest, Goal.CustomSize })
        {
            foreach (var item in intake.Items)
            {
                var job = Job.Batch([item], goal, 150_000)[0];
                var engine = engines.First(e => e.Supports(job.Kind));
                var compressed = await engine.CompressAsync(job, _ => { }, (_, _) => { }, CancellationToken.None);
                if (compressed.PassThrough != null) continue;
                var result = store.Store(compressed.Data, item.Path, compressed.Kind);
                var beside = OriginalWriter.SaveNextToOriginal(result, item.Path, compressed.Kind);
                Assert.True(File.Exists(beside + ":Zone.Identifier"));
                OriginalWriter.SaveToFolder(result, output, item.Path, compressed.Kind);
            }
        }
        var mergeSources = intake.Items.Where(i => i.Kind is ImageKind.Pdf or ImageKind.Jpeg or ImageKind.Png)
            .Select(i => new MergeSource(i.Path, i.Kind)).ToList();
        PdfMerger.Merge(mergeSources, Path.Combine(output, "merged.pdf"));
        Assert.Equal(before, Fingerprint(originals));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(folder), p => Path.GetFileName(p).StartsWith(".smallarizo-"));
        Directory.Delete(folder, true);
    }
}
