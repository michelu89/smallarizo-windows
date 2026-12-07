using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

namespace Smallarizo.Shell.Tests;

public unsafe partial class DataObjectReaderTests
{
    [StructLayout(LayoutKind.Sequential)]
    public struct FormatEtc
    {
        public ushort Format;
        public nint Device;
        public uint Aspect;
        public int Index;
        public uint Tymed;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StgMedium
    {
        public uint Tymed;
        public nint Handle;
        public nint UnknownForRelease;
    }

    [GeneratedComInterface]
    [Guid("0000010e-0000-0000-C000-000000000046")]
    public partial interface IFakeDataObject
    {
        [PreserveSig]
        int GetData(FormatEtc* format, StgMedium* medium);

        [PreserveSig]
        int GetDataHere(FormatEtc* format, StgMedium* medium);

        [PreserveSig]
        int QueryGetData(FormatEtc* format);

        [PreserveSig]
        int GetCanonicalFormatEtc(FormatEtc* format, FormatEtc* result);

        [PreserveSig]
        int SetData(FormatEtc* format, StgMedium* medium, int release);

        [PreserveSig]
        int EnumFormatEtc(uint direction, nint* enumerator);

        [PreserveSig]
        int DAdvise(FormatEtc* format, uint flags, nint sink, uint* connection);

        [PreserveSig]
        int DUnadvise(uint connection);

        [PreserveSig]
        int EnumDAdvise(nint* enumerator);
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint handle);

    [LibraryImport("shlwapi.dll")]
    private static partial nint SHCreateMemStream(byte* data, uint size);

    const int NotFound = unchecked((int)0x80040064);

    static nint Global(byte[] data)
    {
        var handle = GlobalAlloc(0x0042, (nuint)Math.Max(data.Length, 1));
        var pointer = GlobalLock(handle);
        Marshal.Copy(data, 0, pointer, data.Length);
        GlobalUnlock(handle);
        return handle;
    }

    static byte[] Descriptor(params string[] names)
    {
        var data = new byte[4 + names.Length * 592];
        BitConverter.TryWriteBytes(data.AsSpan(0), names.Length);
        for (var i = 0; i < names.Length; i++) Encoding.Unicode.GetBytes(names[i]).CopyTo(data, 4 + i * 592 + 72);
        return data;
    }

    [GeneratedComClass]
    public sealed partial class FakeDataObject(Dictionary<(ushort Format, int Index), byte[]> content, bool asStream) : IFakeDataObject
    {
        public int GetData(FormatEtc* format, StgMedium* medium)
        {
            if (!content.TryGetValue((format->Format, format->Index), out var data)) return NotFound;
            if (asStream && format->Index >= 0 && (format->Tymed & 4) != 0)
            {
                fixed (byte* pointer = data) medium->Handle = SHCreateMemStream(pointer, (uint)data.Length);
                medium->Tymed = 4;
            }
            else
            {
                medium->Handle = Global(data);
                medium->Tymed = 1;
            }
            medium->UnknownForRelease = 0;
            return 0;
        }

        public int QueryGetData(FormatEtc* format) => content.ContainsKey((format->Format, format->Index)) ? 0 : NotFound;

        public int GetDataHere(FormatEtc* format, StgMedium* medium) => unchecked((int)0x80004001);

        public int GetCanonicalFormatEtc(FormatEtc* format, FormatEtc* result) => unchecked((int)0x80004001);

        public int SetData(FormatEtc* format, StgMedium* medium, int release) => unchecked((int)0x80004001);

        public int EnumFormatEtc(uint direction, nint* enumerator) => unchecked((int)0x80004001);

        public int DAdvise(FormatEtc* format, uint flags, nint sink, uint* connection) => unchecked((int)0x80040003);

        public int DUnadvise(uint connection) => unchecked((int)0x80040003);

        public int EnumDAdvise(nint* enumerator) => unchecked((int)0x80040003);
    }

    static DragContent Read(FakeDataObject fake, bool withData)
    {
        var wrappers = new StrategyBasedComWrappers();
        var unknown = wrappers.GetOrCreateComInterfaceForObject(fake, CreateComInterfaceFlags.None);
        try
        {
            var iid = typeof(IFakeDataObject).GUID;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out var dataObject));
            try
            {
                return DataObjectReader.Read(dataObject, withData);
            }
            finally
            {
                Marshal.Release(dataObject);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    static Dictionary<(ushort, int), byte[]> VirtualContent(byte[] first, byte[] second)
    {
        var descriptor = (ushort)RegisterClipboardFormat("FileGroupDescriptorW");
        var contents = (ushort)RegisterClipboardFormat("FileContents");
        return new()
        {
            [(descriptor, -1)] = Descriptor("Holiday.jpg", "notes.txt", "Scan.pdf"),
            [(contents, 0)] = first,
            [(contents, 1)] = [1, 2, 3],
            [(contents, 2)] = second,
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VirtualFilesAreReadOnDropOnly(bool asStream)
    {
        var jpeg = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
        var pdf = "%PDF-1.7"u8.ToArray();
        var fake = new FakeDataObject(VirtualContent(jpeg, pdf), asStream);

        var entering = Read(fake, withData: false);
        Assert.True(entering.HasVirtualFiles);
        Assert.Equal(["Holiday.jpg", "notes.txt", "Scan.pdf"], entering.VirtualNames);
        Assert.Empty(entering.VirtualFiles);
        Assert.True(entering.IsSupported());

        var dropped = Read(fake, withData: true);
        Assert.Equal(2, dropped.VirtualFiles.Count);
        Assert.Equal("Holiday.jpg", dropped.VirtualFiles[0].Name);
        Assert.Equal(jpeg, dropped.VirtualFiles[0].Data);
        Assert.Equal("Scan.pdf", dropped.VirtualFiles[1].Name);
        Assert.Equal(pdf, dropped.VirtualFiles[1].Data);
    }

    [Fact]
    public void FileListsWinOverVirtualFiles()
    {
        var path = @"C:\Pictures\photo.jpg";
        var list = new byte[20 + (path.Length + 2) * 2];
        BitConverter.TryWriteBytes(list.AsSpan(0), 20);
        BitConverter.TryWriteBytes(list.AsSpan(16), 1);
        Encoding.Unicode.GetBytes(path).CopyTo(list, 20);
        var content = VirtualContent([9], [8]);
        content[(15, -1)] = list;

        var dropped = Read(new FakeDataObject(content, false), withData: true);
        Assert.Equal([path], dropped.Paths);
        Assert.Empty(dropped.VirtualFiles);
    }

    [Fact]
    public void UnsupportedVirtualFilesDoNotOpenThePanel()
    {
        var descriptor = (ushort)RegisterClipboardFormat("FileGroupDescriptorW");
        var fake = new FakeDataObject(new() { [(descriptor, -1)] = Descriptor("notes.txt", "archive.zip") }, false);
        Assert.False(Read(fake, withData: false).IsSupported());
    }

    [Fact]
    public void AShortBitmapIsRefused()
    {
        Assert.Null(DataObjectReader.DibToBmp(new byte[12]));
        Assert.NotNull(DataObjectReader.DibToBmp(new byte[40]));
    }
}
