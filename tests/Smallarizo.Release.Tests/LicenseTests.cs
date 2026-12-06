using System.Text.Json;
using System.Text.RegularExpressions;

namespace Smallarizo.Release.Tests;

public partial class LicenseTests
{
    static readonly HashSet<string> Permissive = new(StringComparer.OrdinalIgnoreCase)
    {
        "MIT", "BSD-2-Clause", "BSD-3-Clause", "Apache-2.0", "Zlib", "IJG", "ISC", "BSL-1.0", "Unicode-3.0", "0BSD", "CC0-1.0",
    };

    static readonly Dictionary<string, string> PlatformExceptions = new()
    {
        ["Windows App SDK"] = "Microsoft Software License Terms",
    };

    static readonly string[] Forbidden = ["libheif", "libde265", "x265", "ffmpeg", "libimagequant", "gnutls", "imagesharp", "libavcodec"];

    static readonly Dictionary<string, string> StaticLibraryOwners = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jpeg-static"] = "libjpeg-turbo",
        ["turbojpeg-static"] = "libjpeg-turbo",
        ["libwebp"] = "libwebp",
        ["libsharpyuv"] = "libwebp",
        ["libwebpdemux"] = "libwebp",
        ["libwebpmux"] = "libwebp",
        ["avif"] = "libavif",
        ["libdav1d"] = "dav1d",
        ["jxl_dec_only"] = "libjxl",
        ["jxl"] = "libjxl",
        ["jxl_cms"] = "libjxl",
        ["hwy"] = "Highway",
        ["brotlidec"] = "Brotli",
        ["brotlicommon"] = "Brotli",
        ["brotlienc"] = "Brotli",
        ["qpdf_static"] = "qpdf",
        ["zs"] = "zlib",
        ["zlibstatic"] = "zlib",
        ["oxipng_ffi"] = "oxipng (Rust)",
    };

    sealed record Component(string Name, string Version, string License, string[] Copyright, (string Kind, string Text)[] Sections);

    static List<Component> Components()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Repo.PathOf("src", "Smallarizo.App", "Assets", "ThirdPartyLicenses.json")));
        return document.RootElement.EnumerateArray().Select(e => new Component(
            e.GetProperty("name").GetString() ?? "",
            e.GetProperty("version").GetString() ?? "",
            e.GetProperty("license").GetString() ?? "",
            e.GetProperty("copyright").EnumerateArray().Select(c => c.GetString() ?? "").ToArray(),
            e.GetProperty("sections").EnumerateArray().Select(s => (s.GetProperty("kind").GetString() ?? "", s.GetProperty("text").GetString() ?? "")).ToArray())).ToList();
    }

    [GeneratedRegex(@"\s+(?:AND|OR|WITH)\s+|[()]")]
    private static partial Regex ExpressionSeparator();

    [Fact]
    public void EveryComponentHasAPermissiveLicense()
    {
        var components = Components();
        Assert.NotEmpty(components);
        foreach (var component in components)
        {
            Assert.False(string.IsNullOrWhiteSpace(component.Name));
            Assert.False(string.IsNullOrWhiteSpace(component.License), $"{component.Name} has no license");
            if (PlatformExceptions.TryGetValue(component.Name, out var allowed))
            {
                Assert.Equal(allowed, component.License);
                continue;
            }
            foreach (var token in ExpressionSeparator().Split(component.License).Select(t => t.Trim()).Where(t => t.Length > 0))
            {
                Assert.True(Permissive.Contains(token), $"{component.Name}: license '{token}' is not on the permissive list");
            }
            Assert.DoesNotContain("GPL", component.License, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void EveryComponentCarriesItsLicenseText()
    {
        foreach (var component in Components())
        {
            Assert.Contains(component.Sections, s => s.Kind == "license" && s.Text.Trim().Length > 100);
        }
    }

    [Fact]
    public void ThirdPartyFolderMatchesTheLicenseList()
    {
        foreach (var component in Components())
        {
            var folder = Repo.PathOf("ThirdParty", ThirdPartyFolder(component.Name));
            Assert.True(Directory.Exists(folder), $"ThirdParty folder missing for {component.Name}");
            Assert.Equal(component.Version, File.ReadAllText(Path.Combine(folder, "VERSION")).Trim());
            var texts = Directory.EnumerateFiles(folder).Where(f => Path.GetFileName(f) != "VERSION").Select(f => Lf(File.ReadAllText(f)).Trim()).ToList();
            foreach (var section in component.Sections) Assert.Contains(Lf(section.Text).Trim(), texts);
        }
    }

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static string ThirdPartyFolder(string name)
    {
        var rust = name.EndsWith(" (Rust)", StringComparison.Ordinal);
        var slug = NonAlphanumeric().Replace(name.Replace(" (Rust)", "", StringComparison.Ordinal).ToLowerInvariant(), "-").Trim('-');
        if (slug.StartsWith("c-winrt", StringComparison.Ordinal)) slug = "cswinrt";
        if (slug == "net-runtime") slug = "dotnet-runtime";
        return rust ? Path.Combine("rust", slug) : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    [Fact]
    public void NoCopyleftLibraryIsListed()
    {
        foreach (var component in Components())
        {
            foreach (var name in Forbidden)
            {
                Assert.DoesNotContain(name, component.Name, StringComparison.OrdinalIgnoreCase);
            }
            foreach (var section in component.Sections.Where(s => s.Kind == "license"))
            {
                Assert.DoesNotContain("GNU GENERAL PUBLIC LICENSE", section.Text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("GNU LESSER GENERAL PUBLIC LICENSE", section.Text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void EveryLinkedNativeLibraryIsCovered()
    {
        var names = Components().Select(c => c.Name).ToHashSet();
        var lists = Directory.Exists(Repo.PathOf("artifacts", "native"))
            ? Directory.EnumerateFiles(Repo.PathOf("artifacts", "native"), "static-libs.txt", SearchOption.AllDirectories).ToList()
            : [];
        if (lists.Count == 0) return;
        foreach (var list in lists)
        {
            foreach (var line in File.ReadAllLines(list).Select(l => l.Trim().TrimStart('﻿')).Where(l => l.Length > 0))
            {
                var stem = Path.GetFileNameWithoutExtension(line.Replace('\\', '/').Split('/').Last());
                Assert.True(StaticLibraryOwners.TryGetValue(stem, out var owner), $"{stem} is linked but has no known owner in the license list");
                Assert.Contains(owner, names);
            }
        }
    }

    [Fact]
    public void EveryRustCrateIsCovered()
    {
        var names = Components().Select(c => c.Name).ToHashSet();
        var lockFile = File.ReadAllLines(Repo.PathOf("Rust", "oxipng-ffi", "Cargo.lock"));
        var crates = lockFile.Where(l => l.StartsWith("name = \"", StringComparison.Ordinal)).Select(l => l[8..^1]).Where(n => n != "oxipng-ffi").ToList();
        Assert.NotEmpty(crates);
        foreach (var crate in crates)
        {
            Assert.Contains($"{crate} (Rust)", names);
        }
    }

    [Fact]
    public void OwnLicenseIsGpl3()
    {
        var text = File.ReadAllText(Repo.PathOf("LICENSE"));
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", text);
        Assert.Contains("Version 3", text);
    }
}
