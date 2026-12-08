using System.IO.Compression;

namespace AzMud.Client.Telnet;

/// <summary>Receives a span of bytes (used for data callbacks without allocating).</summary>
public delegate void ByteSpanHandler(ReadOnlySpan<byte> data);

/// <summary>
/// Push-style zlib decompressor for MCCP. Wraps <see cref="ZLibStream"/>, feeding it one byte per
/// read so that no input beyond the end of the compressed stream is ever consumed: when the server
/// ends compression, the bytes that follow are returned to the caller as plain telnet data.
/// </summary>
internal sealed class ZlibInflater : IDisposable
{
    private readonly FeedStream _feed = new();
    private readonly ZLibStream _zlib;
    private readonly byte[] _output = new byte[8192];

    public ZlibInflater() => _zlib = new ZLibStream(_feed, CompressionMode.Decompress);

    /// <summary>True once the end of the compressed stream has been reached.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>
    /// Decompresses <paramref name="input"/>, passing output to <paramref name="onOutput"/>.
    /// Returns the number of input bytes consumed; fewer than <c>input.Length</c> means the stream ended
    /// and the remainder is uncompressed. Throws <see cref="InvalidDataException"/> on corrupt input.
    /// </summary>
    public int Inflate(ReadOnlySpan<byte> input, ByteSpanHandler onOutput)
    {
        if (IsFinished) return 0;
        _feed.SetInput(input);
        // FeedStream hands zlib one byte at a time so that input past the end of the compressed stream is
        // not consumed. That makes ZLibStream.Read produce one output byte per call, so collect the whole
        // batch before reporting it: callers (e.g. the "> " prompt marker stripper) look at a run's tail,
        // which is meaningless when the run arrives one byte at a time.
        var accumulated = 0;
        int n;
        while ((n = _zlib.Read(_output.AsSpan(accumulated))) > 0)
        {
            accumulated += n;
            if (accumulated == _output.Length)
            {
                onOutput(_output.AsSpan(0, accumulated));
                accumulated = 0;
            }
        }
        if (accumulated > 0) onOutput(_output.AsSpan(0, accumulated));
        // Read returned 0: either all input was consumed (need more) or the stream finished.
        var consumed = _feed.Consumed;
        if (_feed.Remaining > 0) IsFinished = true;
        _feed.Clear();
        return consumed;
    }

    public void Dispose() => _zlib.Dispose();

    /// <summary>Read-only stream over the current input chunk that yields at most one byte per read.</summary>
    private sealed class FeedStream : Stream
    {
        private byte[] _buffer = new byte[4096];
        private int _length;
        private int _position;

        public int Consumed => _position;
        public int Remaining => _length - _position;

        public void SetInput(ReadOnlySpan<byte> input)
        {
            if (_buffer.Length < input.Length) _buffer = new byte[Math.Max(input.Length, _buffer.Length * 2)];
            input.CopyTo(_buffer);
            _length = input.Length;
            _position = 0;
        }

        public void Clear() => _length = _position = 0;

        public override int Read(Span<byte> buffer)
        {
            if (_position >= _length || buffer.IsEmpty) return 0;
            buffer[0] = _buffer[_position++];
            return 1;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Streaming zlib compressor for MCCP3: each <see cref="Compress"/> call produces a sync-flushed block.</summary>
internal sealed class ZlibDeflater : IDisposable
{
    private readonly MemoryStream _buffer = new();
    private readonly ZLibStream _zlib;

    public ZlibDeflater() => _zlib = new ZLibStream(_buffer, CompressionLevel.Fastest, leaveOpen: true);

    public byte[] Compress(ReadOnlySpan<byte> data)
    {
        _zlib.Write(data);
        _zlib.Flush(); // Z_SYNC_FLUSH: the peer can decode everything written so far
        var result = _buffer.ToArray();
        _buffer.SetLength(0);
        return result;
    }

    /// <summary>Terminates the compressed stream, returning the final bytes.</summary>
    public byte[] Finish()
    {
        _zlib.Dispose();
        return _buffer.ToArray();
    }

    public void Dispose() => _zlib.Dispose();
}
