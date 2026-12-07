using System.Runtime.InteropServices;
using System.Text;
using Smallarizo.Core;

namespace Smallarizo.Shell;

public static unsafe partial class DataObjectReader
{
    [StructLayout(LayoutKind.Sequential)]
    struct FormatEtc
    {
        public ushort Format;
        public nint Device;
        public uint Aspect;
        public int Index;
        public uint Tymed;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StgMedium
    {
        public uint Tymed;
        public nint Handle;
        public nint UnknownForRelease;
    }

    const ushort CfHdrop = 15;
    const ushort CfDib = 8;
    const ushort CfDibV5 = 17;
    const uint TymedHGlobal = 1;
    const uint TymedStream = 4;
    const long MaxVirtualBytes = 1L << 30;

    [LibraryImport("ole32.dll")]
    private static partial void ReleaseStgMedium(StgMedium* medium);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint handle);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint handle);

    static readonly ushort GroupDescriptor = (ushort)RegisterClipboardFormat("FileGroupDescriptorW");
    static readonly ushort PngFormat = (ushort)RegisterClipboardFormat("PNG");
    static readonly ushort FileContents = (ushort)RegisterClipboardFormat("FileContents");

    static int GetData(nint dataObject, FormatEtc* format, StgMedium* medium) =>
        ((delegate* unmanaged[Stdcall]<nint, FormatEtc*, StgMedium*, int>)(*(*(void***)dataObject + 3)))(dataObject, format, medium);

    static int QueryGetData(nint dataObject, FormatEtc* format) =>
        ((delegate* unmanaged[Stdcall]<nint, FormatEtc*, int>)(*(*(void***)dataObject + 5)))(dataObject, format);

    static int StreamRead(nint stream, byte* buffer, uint count, uint* read) =>
        ((delegate* unmanaged[Stdcall]<nint, byte*, uint, uint*, int>)(*(*(void***)stream + 3)))(stream, buffer, count, read);

    static FormatEtc Format(ushort format) => new() { Format = format, Aspect = 1, Index = -1, Tymed = TymedHGlobal };

    static bool Has(nint dataObject, ushort format)
    {
        var etc = Format(format);
        return QueryGetData(dataObject, &etc) == 0;
    }

    static byte[]? Bytes(nint dataObject, ushort format) => Bytes(dataObject, Format(format));

    static byte[]? Bytes(nint dataObject, FormatEtc etc)
    {
        StgMedium medium;
        if (GetData(dataObject, &etc, &medium) != 0) return null;
        try
        {
            if (medium.Handle == 0) return null;
            return medium.Tymed switch
            {
                TymedHGlobal => GlobalBytes(medium.Handle),
                TymedStream => StreamBytes(medium.Handle),
                _ => null,
            };
        }
        finally
        {
            ReleaseStgMedium(&medium);
        }
    }

    static byte[]? GlobalBytes(nint handle)
    {
        var pointer = GlobalLock(handle);
        if (pointer == 0) return null;
        try
        {
            var size = (int)Math.Min((ulong)GlobalSize(handle), int.MaxValue);
            return new ReadOnlySpan<byte>((void*)pointer, size).ToArray();
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    static byte[]? StreamBytes(nint stream)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        fixed (byte* pointer = buffer)
        {
            while (true)
            {
                uint read = 0;
                var result = StreamRead(stream, pointer, (uint)buffer.Length, &read);
                if (result < 0) return null;
                if (read == 0) break;
                output.Write(buffer, 0, (int)read);
                if (output.Length > MaxVirtualBytes) return null;
            }
        }
        return output.ToArray();
    }

    static List<VirtualFile> ReadVirtualFiles(nint dataObject, IReadOnlyList<string> names)
    {
        var files = new List<VirtualFile>();
        long total = 0;
        for (var index = 0; index < names.Count; index++)
        {
            if (ImageKindExtensions.FromPath(names[index]) == null) continue;
            var etc = new FormatEtc { Format = FileContents, Aspect = 1, Index = index, Tymed = TymedHGlobal | TymedStream };
            if (Bytes(dataObject, etc) is not byte[] data || data.Length == 0) continue;
            total += data.Length;
            if (total > MaxVirtualBytes) break;
            files.Add(new VirtualFile(names[index], data));
        }
        return files;
    }

    public static DragContent Read(nint dataObject, bool withData)
    {
        var paths = new List<string>();
        var drop = Bytes(dataObject, CfHdrop);
        if (drop != null) paths.AddRange(ParseDropFiles(drop));
        var names = new List<string>();
        var hasVirtual = Has(dataObject, GroupDescriptor);
        if (hasVirtual && Bytes(dataObject, GroupDescriptor) is byte[] descriptor) names.AddRange(ParseGroupDescriptor(descriptor));
        var hasImage = Has(dataObject, PngFormat) || Has(dataObject, CfDibV5) || Has(dataObject, CfDib);
        byte[]? png = null, dib = null;
        if (withData && paths.Count == 0 && hasImage)
        {
            png = Bytes(dataObject, PngFormat);
            if (png == null) dib = Bytes(dataObject, CfDibV5) ?? Bytes(dataObject, CfDib);
        }
        var virtualFiles = withData && paths.Count == 0 && names.Count > 0 ? ReadVirtualFiles(dataObject, names) : [];
        return new DragContent(paths, hasVirtual, names, hasImage, png, dib) { VirtualFiles = virtualFiles };
    }

    public static List<string> ParseDropFiles(byte[] data)
    {
        var list = new List<string>();
        if (data.Length < 20) return list;
        var offset = BitConverter.ToInt32(data, 0);
        var wide = BitConverter.ToInt32(data, 16) != 0;
        if (offset < 20 || offset >= data.Length) return list;
        var text = wide ? Encoding.Unicode.GetString(data, offset, data.Length - offset) : Encoding.Default.GetString(data, offset, data.Length - offset);
        foreach (var part in text.Split('\0'))
        {
            if (part.Length == 0) break;
            list.Add(part);
        }
        return list;
    }

    public static List<string> ParseGroupDescriptor(byte[] data)
    {
        const int size = 592;
        const int nameOffset = 72;
        var list = new List<string>();
        if (data.Length < 4) return list;
        var count = BitConverter.ToInt32(data, 0);
        for (var i = 0; i < count; i++)
        {
            var start = 4 + i * size + nameOffset;
            if (start + 520 > data.Length) break;
            var name = Encoding.Unicode.GetString(data, start, 520);
            var end = name.IndexOf('\0');
            list.Add(end >= 0 ? name[..end] : name);
        }
        return list;
    }

    public static byte[]? DibToBmp(byte[] dib)
    {
        if (dib.Length < 40) return null;
        var headerSize = BitConverter.ToInt32(dib, 0);
        var bitCount = BitConverter.ToUInt16(dib, 14);
        var compression = BitConverter.ToInt32(dib, 16);
        var colors = BitConverter.ToInt32(dib, 32);
        if (colors == 0 && bitCount <= 8) colors = 1 << bitCount;
        var masks = compression == 3 && headerSize == 40 ? 12 : 0;
        var offset = 14 + headerSize + masks + colors * 4;
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BitConverter.TryWriteBytes(file.AsSpan(2), file.Length);
        BitConverter.TryWriteBytes(file.AsSpan(10), offset);
        dib.CopyTo(file, 14);
        return file;
    }
}
