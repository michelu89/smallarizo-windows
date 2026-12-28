using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Smallarizo.Tools;

static partial class LicensesCommand
{
    sealed record Section(string Kind, string? Detail, string Text);

    sealed record Entry(string Name, string Version, string License, List<string> Copyright, List<Section> Sections);

    sealed record NativeLibrary(string Name, string Directory, string License, string[] LicenseFiles, string[] NoticeFiles, string[] PatentFiles, string? Acknowledgement = null);

    static readonly string Mit = """
        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.
        """;

    public static int Run(string repoRoot, string outPath)
    {
        var versions = ReadVersions(Path.Combine(repoRoot, "native", "versions.env"));
        var src = Path.Combine(repoRoot, "artifacts", "src");
        var jxlThirdParty = Path.Combine(src, "libjxl", "third_party");
        var natives = new[]
        {
            new NativeLibrary("libjpeg-turbo", Path.Combine(src, "libjpeg-turbo"), "IJG AND BSD-3-Clause AND Zlib", ["LICENSE.md", "README.ijg"], [], [],
                "This software is based in part on the work of the Independent JPEG Group."),
            new NativeLibrary("libwebp", Path.Combine(src, "libwebp"), "BSD-3-Clause", ["COPYING"], [], ["PATENTS"]),
            new NativeLibrary("libavif", Path.Combine(src, "libavif"), "BSD-2-Clause", ["LICENSE"], [], []),
            new NativeLibrary("dav1d", Path.Combine(src, "dav1d"), "BSD-2-Clause", ["COPYING"], [], []),
            new NativeLibrary("libjxl", Path.Combine(src, "libjxl"), "BSD-3-Clause", ["LICENSE"], [], ["PATENTS"]),
            new NativeLibrary("Highway", Path.Combine(jxlThirdParty, "highway"), "Apache-2.0 OR BSD-3-Clause", ["LICENSE", "LICENSE-BSD3"], [], []),
            new NativeLibrary("Brotli", Path.Combine(jxlThirdParty, "brotli"), "MIT", ["LICENSE"], [], []),
            new NativeLibrary("skcms", Path.Combine(jxlThirdParty, "skcms"), "BSD-3-Clause", ["LICENSE"], [], []),
            new NativeLibrary("qpdf", Path.Combine(src, "qpdf"), "Apache-2.0", ["LICENSE.txt"], ["NOTICE.md"], []),
            new NativeLibrary("zlib", Path.Combine(src, "zlib"), "Zlib", ["LICENSE"], [], []),
        };
        var nativeVersions = new Dictionary<string, string>
        {
            ["libjpeg-turbo"] = versions.GetValueOrDefault("LIBJPEG_TURBO_TAG", ""),
            ["libwebp"] = versions.GetValueOrDefault("LIBWEBP_TAG", ""),
            ["libavif"] = versions.GetValueOrDefault("LIBAVIF_TAG", ""),
            ["dav1d"] = versions.GetValueOrDefault("DAV1D_TAG", ""),
            ["libjxl"] = versions.GetValueOrDefault("LIBJXL_TAG", ""),
            ["Highway"] = CMakeProjectVersion(Path.Combine(jxlThirdParty, "highway", "CMakeLists.txt")),
            ["Brotli"] = BrotliVersion(Path.Combine(jxlThirdParty, "brotli", "c", "common", "version.h")),
            ["skcms"] = "bundled with libjxl " + versions.GetValueOrDefault("LIBJXL_TAG", "").TrimStart('v'),
            ["qpdf"] = versions.GetValueOrDefault("QPDF_TAG", ""),
            ["zlib"] = versions.GetValueOrDefault("ZLIB_TAG", ""),
        };

        var entries = new List<Entry>();
        foreach (var library in natives)
        {
            if (!Directory.Exists(library.Directory))
            {
                Console.Error.WriteLine($"missing source: {library.Directory} (run native/build.ps1 first)");
                return 1;
            }
            var sections = new List<Section>();
            if (library.Acknowledgement != null) sections.Add(new Section("acknowledgement", null, library.Acknowledgement));
            var multiple = library.LicenseFiles.Length > 1;
            foreach (var file in library.LicenseFiles) sections.Add(new Section("license", multiple ? file : null, ReadText(library.Directory, file)));
            foreach (var file in library.NoticeFiles) sections.Add(new Section("notice", null, ReadText(library.Directory, file)));
            foreach (var file in library.PatentFiles) sections.Add(new Section("patents", null, ReadText(library.Directory, file)));
            entries.Add(new Entry(library.Name, nativeVersions[library.Name].TrimStart('v'), library.License, Copyrights(sections), sections));
        }

        entries.AddRange(RustCrates(Path.Combine(repoRoot, "Rust", "oxipng-ffi")));
        entries.AddRange(DotNetComponents(repoRoot));

        var array = new JsonArray();
        foreach (var entry in entries)
        {
            var sections = new JsonArray();
            foreach (var section in entry.Sections)
            {
                sections.Add(new JsonObject { ["kind"] = section.Kind, ["detail"] = section.Detail, ["text"] = Lf(section.Text) });
            }
            var copyright = new JsonArray();
            foreach (var line in entry.Copyright) copyright.Add(line);
            array.Add(new JsonObject
            {
                ["name"] = entry.Name,
                ["version"] = entry.Version,
                ["license"] = entry.License,
                ["copyright"] = copyright,
                ["sections"] = sections,
            });
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        var options = new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(outPath, array.ToJsonString(options) + "\n", new UTF8Encoding(false));
        Console.WriteLine($"{entries.Count} components written to {outPath}");
        return 0;
    }

    static Dictionary<string, string> ReadVersions(string path)
    {
        var result = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(path))
        {
            var index = line.IndexOf('=');
            if (index > 0 && !line.StartsWith('#')) result[line[..index].Trim()] = line[(index + 1)..].Trim();
        }
        return result;
    }

    static string CMakeProjectVersion(string path)
    {
        var match = ProjectVersion().Match(File.ReadAllText(path));
        return match.Success ? match.Groups[1].Value : "";
    }

    static string BrotliVersion(string path)
    {
        var text = File.ReadAllText(path);
        string Part(string name) => Regex.Match(text, $@"#define BROTLI_VERSION_{name} (\d+)").Groups[1].Value;
        return $"{Part("MAJOR")}.{Part("MINOR")}.{Part("PATCH")}";
    }

    static string Lf(string text) => text.Replace("\r\n", "\n");

    static string ReadText(string directory, string file) =>
        File.ReadAllText(Path.Combine(directory, file)).Replace("\r\n", "\n").Trim();

    static List<string> Copyrights(IEnumerable<Section> sections)
    {
        var lines = new List<string>();
        foreach (var section in sections)
        {
            foreach (var raw in section.Text.Split('\n'))
            {
                var line = raw.Replace("<br>", "").Trim().TrimStart('*', '#', '/', ' ').Trim();
                if (CopyrightLine().IsMatch(line) && !line.Contains("notice", StringComparison.OrdinalIgnoreCase)
                    && !line.Contains("holder", StringComparison.OrdinalIgnoreCase) && !lines.Contains(line))
                {
                    lines.Add(line);
                }
            }
        }
        return lines;
    }

    static IEnumerable<Entry> RustCrates(string manifestDirectory)
    {
        var start = new ProcessStartInfo("cargo", "metadata --format-version 1 --locked --filter-platform x86_64-pc-windows-msvc")
        {
            WorkingDirectory = manifestDirectory,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("cargo not found");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("cargo metadata failed");
        using var metadata = JsonDocument.Parse(output);
        var list = new List<Entry>();
        foreach (var package in metadata.RootElement.GetProperty("packages").EnumerateArray())
        {
            var name = package.GetProperty("name").GetString()!;
            if (name == "oxipng-ffi") continue;
            var version = package.GetProperty("version").GetString()!;
            var license = package.GetProperty("license").GetString() ?? "";
            var directory = Path.GetDirectoryName(package.GetProperty("manifest_path").GetString()!)!;
            var sections = new List<Section>();
            var files = Directory.GetFiles(directory)
                .Where(f => LicenseFile().IsMatch(Path.GetFileName(f)))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToList();
            foreach (var file in files)
            {
                var fileName = Path.GetFileName(file);
                var kind = fileName.StartsWith("NOTICE", StringComparison.OrdinalIgnoreCase) ? "notice" : "license";
                sections.Add(new Section(kind, files.Count > 1 ? fileName : null, ReadText(directory, fileName)));
            }
            foreach (var bundled in Directory.GetDirectories(directory))
            {
                var copying = Directory.GetFiles(bundled).FirstOrDefault(f => LicenseFile().IsMatch(Path.GetFileName(f)));
                if (copying != null) sections.Add(new Section("bundled", Path.GetFileName(bundled), ReadText(bundled, Path.GetFileName(copying))));
            }
            if (sections.Count == 0) throw new InvalidOperationException($"no license text for crate {name}");
            var copyright = Copyrights(sections);
            if (copyright.Count == 0 && package.TryGetProperty("authors", out var authors))
            {
                foreach (var author in authors.EnumerateArray()) copyright.Add("Copyright (c) " + author.GetString());
            }
            list.Add(new Entry(name + " (Rust)", version, license, copyright, sections));
        }
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
    }

    static string NuGetRoot() =>
        Environment.GetEnvironmentVariable("NUGET_PACKAGES")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    static Dictionary<string, string> PackageVersions(string projectPath) =>
        XDocument.Load(projectPath).Descendants("PackageReference")
            .ToDictionary(p => p.Attribute("Include")!.Value, p => p.Attribute("Version")!.Value);

    static string PackageDirectory(string id, string? version = null)
    {
        var root = Path.Combine(NuGetRoot(), id);
        if (!Directory.Exists(root)) throw new InvalidOperationException($"NuGet package {id} not restored");
        if (version != null) return Path.Combine(root, version);
        return Directory.GetDirectories(root).OrderBy(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version()).Last();
    }

    static IEnumerable<Entry> DotNetComponents(string repoRoot)
    {
        var packages = PackageVersions(Path.Combine(repoRoot, "src", "Smallarizo.App", "Smallarizo.App.csproj"));

        var runtime = PackageDirectory("microsoft.netcore.app.runtime.win-x64");
        var runtimeVersion = Path.GetFileName(runtime);
        yield return new Entry(".NET Runtime", runtimeVersion, "MIT", ["Copyright (c) .NET Foundation and Contributors"],
        [
            new Section("license", null, ReadText(runtime, "LICENSE.TXT")),
            new Section("notice", null, ReadText(runtime, "THIRD-PARTY-NOTICES.TXT")),
        ]);

        var projection = PackageDirectory("microsoft.windows.sdk.net.ref");
        yield return new Entry("C#/WinRT and Windows SDK projection", Path.GetFileName(projection), "MIT", ["Copyright (c) Microsoft Corporation."],
            [new Section("license", null, "MIT License\n\nCopyright (c) Microsoft Corporation.\n\n" + Mit.Replace("\r\n", "\n"))]);

        var cswin32 = PackageDirectory("microsoft.windows.cswin32", packages["Microsoft.Windows.CsWin32"]);
        yield return new Entry("CsWin32", Path.GetFileName(cswin32), "MIT", ["Copyright (c) Microsoft Corporation."],
        [
            new Section("license", null, "MIT License\n\nCopyright (c) Microsoft Corporation.\n\n" + Mit.Replace("\r\n", "\n")),
            new Section("notice", null, ReadText(cswin32, "NOTICE.txt")),
        ]);

        var winui = PackageDirectory("microsoft.windowsappsdk.winui", packages["Microsoft.WindowsAppSDK.WinUI"]);
        yield return new Entry("Windows App SDK", Path.GetFileName(winui), "Microsoft Software License Terms", ["Copyright (c) Microsoft Corporation."],
        [
            new Section("license", null, ReadText(winui, "license.txt")),
            new Section("notice", null, ReadText(winui, "NOTICE.txt")),
        ]);
    }

    [GeneratedRegex(@"project\(\s*\w+\s+VERSION\s+([\d.]+)")]
    private static partial Regex ProjectVersion();

    [GeneratedRegex(@"^(Copyright|\(c\)|©)\s*(\(c\)|©)?\s*\d{4}|^Copyright\s+(\(C\)|\(c\)|©)", RegexOptions.IgnoreCase)]
    private static partial Regex CopyrightLine();

    [GeneratedRegex(@"^(LICEN[CS]E|COPYING|NOTICE|UNLICENSE)([-._].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LicenseFile();
}
