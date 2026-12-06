using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Release.Tests;

public class OfflineTests
{
    static readonly string[] NetworkModules = ["ws2_32.dll", "winhttp.dll", "wininet.dll", "iphlpapi.dll", "dnsapi.dll", "urlmon.dll", "mswsock.dll", "websocket.dll"];

    static IEnumerable<string> PublishedExecutables()
    {
        var custom = Environment.GetEnvironmentVariable("SMZ_PUBLISH_DIR");
        var roots = custom != null ? [custom] : Directory.Exists(Repo.PathOf("artifacts", "publish")) ? Directory.GetDirectories(Repo.PathOf("artifacts", "publish")) : Array.Empty<string>();
        return roots.Select(r => Path.Combine(r, "Smallarizo.exe")).Where(File.Exists);
    }

    [Fact]
    public void PublishedExeImportsNoNetworkModule()
    {
        var executables = PublishedExecutables().ToList();
        if (Environment.GetEnvironmentVariable("SMZ_REQUIRE_PUBLISH") == "1") Assert.NotEmpty(executables);
        foreach (var exe in executables)
        {
            var imports = PeImports.Read(exe);
            Assert.NotEmpty(imports);
            Assert.Contains(imports, i => i.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase));
            foreach (var module in NetworkModules)
            {
                Assert.DoesNotContain(imports, i => i.Equals(module, StringComparison.OrdinalIgnoreCase));
            }
            Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(exe)!, "System.Net.Http.dll")), "System.Net.Http.dll ships with the app");
        }
    }

    [Fact]
    public void SourceUsesNoNetworkApi()
    {
        string[] banned = ["System.Net.Http", "System.Net.Sockets", "HttpClient", "WebClient", "WebRequest", "System.Net.WebSockets", "Windows.Web.Http", "TcpClient", "UdpClient"];
        foreach (var file in Repo.SourceFiles("*.cs").Where(f => !f.Contains("Smallarizo.Release.Tests")))
        {
            var text = File.ReadAllText(file);
            foreach (var word in banned) Assert.False(text.Contains(word, StringComparison.Ordinal), $"{file} mentions {word}");
        }
    }

    [Fact]
    public void ManifestRequestsNoNetworkCapability()
    {
        var manifest = File.ReadAllText(Repo.PathOf("packaging", "AppxManifest.xml"));
        Assert.DoesNotContain("internetClient", manifest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("privateNetworkClientServer", manifest, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RepositoryTextAvoidsTheMessengerBrand()
    {
        var word = Encoding.ASCII.GetString(Convert.FromBase64String("V2hhdHNBcHA="));
        var files = Repo.SourceFiles("*.*")
            .Concat(Directory.EnumerateFiles(Repo.Root, "*.md"))
            .Concat(Directory.Exists(Repo.PathOf("docs")) ? Directory.EnumerateFiles(Repo.PathOf("docs"), "*.*", SearchOption.AllDirectories) : [])
            .Concat(WebsiteFiles())
            .Where(f => Path.GetExtension(f) is ".cs" or ".md" or ".json" or ".resw" or ".xml" or ".csproj" or ".yml" or ".ps1" or ".ts" or ".astro" or ".mjs" or ".css");
        foreach (var file in files)
        {
            Assert.False(File.ReadAllText(file).Contains(word, StringComparison.OrdinalIgnoreCase), $"{file} mentions the brand");
        }
    }

    static IEnumerable<string> WebsiteFiles()
    {
        var website = Repo.PathOf("website");
        if (!Directory.Exists(website)) return [];
        var skip = new[] { "node_modules", "dist", ".astro" }.Select(name => Path.DirectorySeparatorChar + name + Path.DirectorySeparatorChar).ToArray();
        return Directory.EnumerateFiles(website, "*.*", SearchOption.AllDirectories)
            .Where(path => !skip.Any(part => path.Contains(part, StringComparison.Ordinal)));
    }
}

static class PeImports
{
    public static List<string> Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var pe = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x3C));
        if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pe)) != 0x00004550) throw new InvalidDataException("not a PE file");
        var sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pe + 6));
        var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pe + 20));
        var optional = pe + 24;
        var magic = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(optional));
        var directories = optional + (magic == 0x20B ? 112 : 96);
        var importRva = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(directories + 8));
        var sections = optional + optionalSize;
        int ToOffset(uint rva)
        {
            for (var i = 0; i < sectionCount; i++)
            {
                var header = sections + i * 40;
                var virtualSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(header + 8));
                var virtualAddress = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(header + 12));
                var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(header + 16));
                var rawPointer = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(header + 20));
                if (rva >= virtualAddress && rva < virtualAddress + Math.Max(virtualSize, rawSize)) return (int)(rva - virtualAddress + rawPointer);
            }
            throw new InvalidDataException("RVA outside sections");
        }
        var result = new List<string>();
        if (importRva == 0) return result;
        for (var descriptor = ToOffset(importRva); ; descriptor += 20)
        {
            var nameRva = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(descriptor + 12));
            if (nameRva == 0) break;
            var start = ToOffset(nameRva);
            var end = Array.IndexOf(data, (byte)0, start);
            result.Add(Encoding.ASCII.GetString(data, start, end - start));
        }
        return result;
    }
}
