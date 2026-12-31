using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using LazyControl.Core;
using IDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using IStream = System.Runtime.InteropServices.ComTypes.IStream;

namespace LazyControl;

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class VirtualFiles(RemoteFiles files) : IDataObject, IBackgroundPaste
{
    private const int NotSupported = unchecked((int)0x80004001);
    private const int WrongFormat = unchecked((int)0x80040064);
    private const int ReadFailed = unchecked((int)0x8003001E);
    private const int NoAdvice = unchecked((int)0x80040003);
    private const int SameFormat = 0x00040130;
    private const int DescriptorSize = 592;
    private const int AttributesAt = 36;
    private const int ModifiedAt = 56;
    private const int SizeHighAt = 64;
    private const int SizeLowAt = 68;
    private const int NameAt = 72;
    private const uint DescriptorFlags = 0x80004064;
    private const uint Folder = 0x10;
    private const uint Normal = 0x80;
    private const uint CopyEffect = 1;
    private static readonly short Descriptor = IdOf("FileGroupDescriptorW");
    private static readonly short Contents = IdOf("FileContents");
    private static readonly short Zone = IdOf("ZoneIdentifier");
    private static readonly short Effect = IdOf("Preferred DropEffect");
    private static readonly short Received = IdOf(ClipboardFormats.Received);
    private static readonly short Unwatched = IdOf(ClipboardFormats.NoMonitoring);
    private static readonly short[] Formats = [Descriptor, Contents, Zone, Effect, Received, Unwatched];
    private IReadOnlyList<FileItem> _items = [];
    private volatile int _last = -1;
    private volatile bool _inBackground = true;
    private volatile bool _running;

    public bool IsOffered => files.IsCurrent;

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        medium = default;
        try
        {
            if (format.cfFormat == Descriptor) Give(Describe(_items = files.List()), out medium);
            else if (format.cfFormat == Contents && format.lindex >= 0) Give(new RemoteStream(files.Open(_last = format.lindex)), out medium);
            else if (format.cfFormat == Zone && _last is >= 0 and var last && last < _items.Count && _items[last].Zone is { } zone) Give(Number((uint)zone), out medium);
            else if (format.cfFormat == Effect) Give(Number(CopyEffect), out medium);
            else if (format.cfFormat == Received || format.cfFormat == Unwatched) Give(Number(1), out medium);
            else throw new COMException("The format is not offered.", WrongFormat);
        }
        catch (Exception error) when (error is not COMException)
        {
            throw new COMException(error.Message, ReadFailed);
        }
    }

    public int QueryGetData(ref FORMATETC format) => Formats.Contains(format.cfFormat) ? 0 : WrongFormat;

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
    {
        if (direction != DATADIR.DATADIR_GET) throw new COMException("Only reading is offered.", NotSupported);
        var formats = Formats.Select(format => new FORMATETC
        {
            cfFormat = format, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1,
            tymed = format == Contents ? TYMED.TYMED_ISTREAM : TYMED.TYMED_HGLOBAL
        }).ToArray();
        Marshal.ThrowExceptionForHR(SHCreateStdEnumFmtEtc(formats.Length, formats, out var list));
        return list;
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new COMException("Not offered.", NotSupported);

    public int GetCanonicalFormatEtc(ref FORMATETC format, out FORMATETC same)
    {
        same = format;
        same.ptd = 0;
        return SameFormat;
    }

    public void SetData(ref FORMATETC format, ref STGMEDIUM medium, bool release) => throw new COMException("Not offered.", NotSupported);

    public int DAdvise(ref FORMATETC format, ADVF advice, IAdviseSink sink, out int connection)
    {
        connection = 0;
        return NoAdvice;
    }

    public void DUnadvise(int connection) => throw new COMException("Not offered.", NoAdvice);

    public int EnumDAdvise(out IEnumSTATDATA? list)
    {
        list = null;
        return NoAdvice;
    }

    public void SetAsyncMode(int on) => _inBackground = on != 0;

    public void GetAsyncMode(out int on) => on = _inBackground ? -1 : 0;

    public void StartOperation(nint reserved) => files.IsBusy = _running = true;

    public void InOperation(out int running) => running = _running ? -1 : 0;

    public void EndOperation(int result, nint reserved, uint effects)
    {
        files.IsBusy = _running = false;
        files.Finish(result >= 0 && effects != 0);
    }

    private static short IdOf(string format) => (short)DataFormats.GetDataFormat(format).Id;

    private static byte[] Number(uint value) => BitConverter.GetBytes(value);

    private static byte[] Describe(IReadOnlyList<FileItem> items)
    {
        var content = new byte[sizeof(int) + DescriptorSize * items.Count];
        BinaryPrimitives.WriteInt32LittleEndian(content, items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var entry = content.AsSpan(sizeof(int) + DescriptorSize * index, DescriptorSize);
            BinaryPrimitives.WriteUInt32LittleEndian(entry, DescriptorFlags);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[AttributesAt..], item.IsFolder ? Folder : Normal);
            BinaryPrimitives.WriteInt64LittleEndian(entry[ModifiedAt..], item.ModifiedUtc.ToFileTimeUtc());
            BinaryPrimitives.WriteUInt32LittleEndian(entry[SizeHighAt..], (uint)((item.Size ?? 0) >> 32));
            BinaryPrimitives.WriteUInt32LittleEndian(entry[SizeLowAt..], (uint)(item.Size ?? 0));
            MemoryMarshal.AsBytes(item.Path.Replace('/', '\\').AsSpan()).CopyTo(entry[NameAt..]);
        }
        return content;
    }

    private static void Give(byte[] content, out STGMEDIUM medium)
    {
        medium = new() { tymed = TYMED.TYMED_HGLOBAL, unionmember = Marshal.AllocHGlobal(content.Length) };
        Marshal.Copy(content, 0, medium.unionmember, content.Length);
    }

    private static void Give(RemoteStream stream, out STGMEDIUM medium) =>
        medium = new() { tymed = TYMED.TYMED_ISTREAM, unionmember = Marshal.GetComInterfaceForObject<RemoteStream, IStream>(stream) };

    [DllImport("shell32.dll")]
    private static extern int SHCreateStdEnumFmtEtc(int count, FORMATETC[] formats, out IEnumFORMATETC list);

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class RemoteStream(Stream content) : IStream
    {
        private const int CopySize = 1_048_576;
        private const int StreamType = 2;

        public void Read(byte[] buffer, int count, nint read)
        {
            var filled = Attempt(() => content.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false));
            if (read != 0) Marshal.WriteInt32(read, filled);
        }

        public void Seek(long offset, int origin, nint position)
        {
            var reached = Attempt(() => content.Seek(offset, (SeekOrigin)origin));
            if (position != 0) Marshal.WriteInt64(position, reached);
        }

        public void CopyTo(IStream target, long count, nint read, nint written)
        {
            var buffer = new byte[CopySize];
            long copied = 0;
            while (copied < count)
            {
                var length = Attempt(() => content.Read(buffer, 0, (int)Math.Min(CopySize, count - copied)));
                if (length == 0) break;
                target.Write(buffer, length, 0);
                copied += length;
            }
            if (read != 0) Marshal.WriteInt64(read, copied);
            if (written != 0) Marshal.WriteInt64(written, copied);
        }

        public void Stat(out STATSTG info, int flags) => info = new() { type = StreamType, cbSize = content.Length };

        public void Write(byte[] buffer, int count, nint written) => throw new COMException("Only reading is offered.", NotSupported);

        public void SetSize(long size) => throw new COMException("Only reading is offered.", NotSupported);

        public void Clone(out IStream copy) => throw new COMException("Not offered.", NotSupported);

        public void LockRegion(long offset, long count, int kind) => throw new COMException("Not offered.", NotSupported);

        public void UnlockRegion(long offset, long count, int kind) => throw new COMException("Not offered.", NotSupported);

        public void Commit(int flags) { }

        public void Revert() { }

        private static T Attempt<T>(Func<T> action)
        {
            try
            {
                return action();
            }
            catch (Exception error) when (error is IOException or ArgumentException or ObjectDisposedException)
            {
                throw new COMException(error.Message, ReadFailed);
            }
        }
    }
}

[ComImport, Guid("3D8B0590-F691-11d2-8EA9-006097DF5BD4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IBackgroundPaste
{
    void SetAsyncMode(int on);
    void GetAsyncMode(out int on);
    void StartOperation(nint reserved);
    void InOperation(out int running);
    void EndOperation(int result, nint reserved, uint effects);
}
