using System.Buffers.Binary;

namespace TroubleCouple.Application.Clips;

/// <summary>
/// What the hub needs from an uploaded mp4 (D31): that it is one (an <c>ftyp</c> box first) and how long it is (the
/// <c>mvhd</c> movie header inside <c>moov</c>). Reads only box headers, so a large file is not loaded into memory.
/// </summary>
public sealed record Mp4Info(int DurationSec)
{
    /// <summary>Null when the stream is not an mp4. Leaves the stream position wherever reading stopped.</summary>
    public static Mp4Info? Read(Stream file)
    {
        var header = new byte[16];
        if (!ReadExactly(file, header, 8) || header.AsSpan(4, 4).SequenceEqual("ftyp"u8) is false)
        {
            return null;
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (!Skip(file, size - 8))
        {
            return new Mp4Info(0);
        }

        // Top-level boxes until moov; then descend into moov (its children follow its header) until mvhd.
        while (ReadExactly(file, header, 8))
        {
            long boxSize = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = header.AsSpan(4, 4);
            var headerSize = 8;
            if (boxSize == 1)
            {
                if (!ReadExactly(file, header.AsSpan(8), 8))
                {
                    break;
                }

                boxSize = (long)BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8));
                headerSize = 16;
            }

            if (type.SequenceEqual("moov"u8))
            {
                continue;
            }

            if (type.SequenceEqual("mvhd"u8))
            {
                return new Mp4Info(ReadDuration(file));
            }

            if (boxSize < headerSize || !Skip(file, boxSize - headerSize))
            {
                break;
            }
        }

        return new Mp4Info(0);
    }

    private static int ReadDuration(Stream file)
    {
        var body = new byte[32];
        if (!ReadExactly(file, body, 4))
        {
            return 0;
        }

        // Version 0: creation(4) modification(4) timescale(4) duration(4); version 1: 8, 8, 4, 8.
        var version = body[0];
        var length = version == 1 ? 28 : 16;
        if (!ReadExactly(file, body.AsSpan(4), length))
        {
            return 0;
        }

        var (timescale, duration) = version == 1
            ? (BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(20)), BinaryPrimitives.ReadUInt64BigEndian(body.AsSpan(24)))
            : (BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(12)), (ulong)BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16)));
        return timescale == 0 ? 0 : (int)Math.Round(duration / (double)timescale);
    }

    private static bool ReadExactly(Stream file, Span<byte> buffer, int count)
    {
        var read = 0;
        while (read < count)
        {
            var n = file.Read(buffer.Slice(read, count - read));
            if (n == 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }

    private static bool Skip(Stream file, long count)
    {
        if (count < 0)
        {
            return false;
        }

        if (file.CanSeek)
        {
            if (file.Position + count > file.Length)
            {
                return false;
            }

            file.Seek(count, SeekOrigin.Current);
            return true;
        }

        var buffer = new byte[8192];
        while (count > 0)
        {
            var n = file.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (n == 0)
            {
                return false;
            }

            count -= n;
        }

        return true;
    }
}
