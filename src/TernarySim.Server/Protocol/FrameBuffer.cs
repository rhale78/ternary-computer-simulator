using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace TernarySim.Server.Protocol;

/// <summary>
/// Builds the binary frames of web/src/net/protocol.ts for one browser and remembers what was sent before, so that a
/// block without changes is left out. All memory is reused from frame to frame.
/// </summary>
public sealed class FrameBuffer : IBufferWriter<byte>
{
    public const int HeaderSize = 16;
    public const int BlockHeaderSize = 8;

    private sealed class SentBlock
    {
        public byte[] Data = [];
        public int Length = -1;
    }

    private readonly Dictionary<int, SentBlock> _sent = new Dictionary<int, SentBlock>();
    private readonly Utf8JsonWriter _json;
    private byte[] _data = new byte[16384];
    private int _length;
    private int _blocks;
    private int _blockStart;
    private int _blockKey;

    public FrameBuffer()
    {
        _json = new Utf8JsonWriter(this);
    }

    public int BlockCount => _blocks;

    public ReadOnlyMemory<byte> Written => _data.AsMemory(0, _length);

    public void Begin(double cycle)
    {
        _length = HeaderSize;
        _blocks = 0;
        "TRN1"u8.CopyTo(_data);
        BinaryPrimitives.WriteDoubleLittleEndian(_data.AsSpan(8), cycle);
    }

    public ReadOnlyMemory<byte> End()
    {
        BinaryPrimitives.WriteInt32LittleEndian(_data.AsSpan(4), _blocks);
        return Written;
    }

    public void BeginBlock(byte type, int id)
    {
        _blockStart = _length;
        _blockKey = (type << 16) | (id & 0xFFFF);
        Span<byte> header = Reserve(BlockHeaderSize);
        header.Clear();
        header[0] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], (ushort)id);
    }

    /// <summary>Space for the next bytes of the payload. The content is undefined and must be written completely.</summary>
    public Span<byte> Reserve(int count)
    {
        Grow(count);
        Span<byte> span = _data.AsSpan(_length, count);
        _length += count;
        return span;
    }

    /// <summary>Closes the block, or takes it back when its payload is the same as last time.</summary>
    /// <returns>True when the block stays in the frame.</returns>
    public bool EndBlock()
    {
        int payloadStart = _blockStart + BlockHeaderSize;
        ReadOnlySpan<byte> payload = _data.AsSpan(payloadStart, _length - payloadStart);
        if (!_sent.TryGetValue(_blockKey, out SentBlock? sent))
        {
            sent = new SentBlock();
            _sent.Add(_blockKey, sent);
        }
        if (sent.Length == payload.Length && payload.SequenceEqual(sent.Data.AsSpan(0, sent.Length)))
        {
            _length = _blockStart;
            return false;
        }
        if (sent.Data.Length < payload.Length)
        {
            sent.Data = new byte[Math.Max(payload.Length, sent.Data.Length * 2)];
        }
        payload.CopyTo(sent.Data);
        sent.Length = payload.Length;
        FinishBlock(payload.Length);
        return true;
    }

    /// <summary>
    /// Closes a screen block of fine graphics. When the last block that went out was one too, only the rows that differ from it stay:
    /// as pieces of first row, number of rows, and the rows themselves. A frame that was not built changes nothing here, so the
    /// browser always has the picture to which the rows belong.
    /// </summary>
    public bool EndPicture(int rowTrytes)
    {
        int start = _blockStart + BlockHeaderSize;
        Span<short> picture = MemoryMarshal.Cast<byte, short>(_data.AsSpan(start, _length - start));
        SentBlock? sent = _sent.GetValueOrDefault(_blockKey);
        if (sent is null || sent.Length != _length - start)
        {
            return EndBlock();
        }
        Span<short> before = MemoryMarshal.Cast<byte, short>(sent.Data.AsSpan(0, sent.Length));
        if (picture.SequenceEqual(before))
        {
            _length = _blockStart;
            return false;
        }
        int rows = (picture.Length - Block.ScreenHeader) / rowTrytes;
        int runs = 0;
        int at = Block.ScreenHeader;
        for (int row = 0; row < rows; row++)
        {
            int first = row;
            while (row < rows && !RowOf(picture, row).SequenceEqual(RowOf(before, row)))
            {
                row++;
            }
            if (row == first)
            {
                continue;
            }
            int from = Block.ScreenHeader + (first * rowTrytes);
            int count = (row - first) * rowTrytes;
            picture.Slice(from, count).CopyTo(before[from..]);
            if (row - first == rows)
            {
                // Everything is new, and the whole picture is not longer.
                picture[..Block.ScreenHeader].CopyTo(before);
                FinishBlock(_length - start);
                return true;
            }
            // From the copy, because the piece moves up in the block. It never reaches rows that are still to be compared:
            // before it there is at least one row that stays out, or only the two words that the first piece needs.
            picture[at] = (short)first;
            picture[at + 1] = (short)(row - first);
            before.Slice(from, count).CopyTo(picture[(at + 2)..]);
            at += 2 + count;
            runs++;
        }
        picture[..Block.ScreenHeader].CopyTo(before);
        picture[Block.ScreenPart] = 1;
        picture[Block.ScreenPart + 1] = (short)runs;
        _length = start + (at * sizeof(short));
        FinishBlock(_length - start);
        return true;

        Span<short> RowOf(Span<short> all, int row)
        {
            return all.Slice(Block.ScreenHeader + (row * rowTrytes), rowTrytes);
        }
    }

    private void FinishBlock(int length)
    {
        BinaryPrimitives.WriteInt32LittleEndian(_data.AsSpan(_blockStart + 4), length);
        int padding = -length & 7;
        Reserve(padding).Clear();
        _blocks++;
    }

    /// <summary>Drops the block that was begun, for example when what it shows does not exist.</summary>
    public void CancelBlock()
    {
        _length = _blockStart;
    }

    public bool AddJson<T>(byte type, int id, T value, JsonTypeInfo<T> typeInfo)
    {
        BeginBlock(type, id);
        _json.Reset(this);
        JsonSerializer.Serialize(_json, value, typeInfo);
        _json.Flush();
        return EndBlock();
    }

    /// <summary>Makes the next frame carry this block even if nothing changed.</summary>
    public void Forget(byte type, int id)
    {
        _sent.Remove((type << 16) | (id & 0xFFFF));
    }

    public void ForgetType(byte type)
    {
        foreach (int key in _sent.Keys.Where((int k) => k >> 16 == type).ToArray())
        {
            _sent.Remove(key);
        }
    }

    /// <summary>Makes the next frame a complete one.</summary>
    public void ForgetEverything()
    {
        _sent.Clear();
    }

    void IBufferWriter<byte>.Advance(int count)
    {
        _length += count;
    }

    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint)
    {
        Grow(Math.Max(sizeHint, 256));
        return _data.AsMemory(_length);
    }

    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint)
    {
        Grow(Math.Max(sizeHint, 256));
        return _data.AsSpan(_length);
    }

    private void Grow(int count)
    {
        if (_length + count > _data.Length)
        {
            Array.Resize(ref _data, Math.Max(_length + count, _data.Length * 2));
        }
    }
}
