using System;

namespace OpenCompote.SGA.Tests;

/// <summary>
/// Mock stream where i can fealty set Reading, Writing and Seeking flags so i can test the streams easily.
/// </summary>
public class MockStream : Stream
{
    private readonly bool _canRead;
    private readonly bool _canSeek;
    private readonly bool _canWrite;
    private readonly MemoryStream _innerStream;

    public override bool CanRead => _canRead;

    public override bool CanSeek => _canSeek;

    public override bool CanWrite => _canWrite;

    public override long Length => _innerStream.Length;

    public override long Position { get => _innerStream.Position; 
        set{
            if (!_canSeek)
                throw new NotSupportedException("Stream does not support seeking!");
            _innerStream.Position = value;
        } 
    }

    public MockStream(MemoryStream innerStream, bool canRead = true, bool canSeek = true, bool canWrite = true)
    {
        _innerStream = innerStream;
        _canRead = canRead;
        _canSeek = canSeek;
        _canWrite = canWrite;
    }

    public override void Flush()
    {
        _innerStream.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (!_canRead)
            throw new NotSupportedException("Stream does not support seeking!");

        return _innerStream.Read(buffer, offset, count);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        if (!_canSeek)
            throw new NotSupportedException("Stream does not support seeking!");

        return _innerStream.Seek(offset, origin);
    }

    public override void SetLength(long value)
    {
        if (!_canWrite)
            throw new NotSupportedException("Stream does not support writing!");

        _innerStream.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (!_canWrite)
            throw new NotSupportedException("Stream does not support writing!");

        _innerStream.Write(buffer,offset,count);
    }
}
