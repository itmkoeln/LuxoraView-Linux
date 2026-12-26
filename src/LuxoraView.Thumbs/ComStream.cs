using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace LuxoraView.Thumbs;

/// <summary>Adapter: COM-IStream (vom Explorer übergeben) → System.IO.Stream (read-only, seekbar).</summary>
internal sealed class ComStream : Stream
{
    private readonly IStream _s;
    public ComStream(IStream s) { _s = s; }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;

    public override long Length
    {
        get { _s.Stat(out STATSTG st, 1 /* STATFLAG_NONAME */); return st.cbSize; }
    }

    public override long Position
    {
        get => Seek(0, SeekOrigin.Current);
        set => Seek(value, SeekOrigin.Begin);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var p = Marshal.AllocHGlobal(4);
        try
        {
            var tmp = offset == 0 ? buffer : new byte[count];
            _s.Read(tmp, count, p);
            int n = Marshal.ReadInt32(p);
            if (!ReferenceEquals(tmp, buffer)) Array.Copy(tmp, 0, buffer, offset, n);
            return n;
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var p = Marshal.AllocHGlobal(8);
        try
        {
            _s.Seek(offset, (int)origin, p);
            return Marshal.ReadInt64(p);
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
