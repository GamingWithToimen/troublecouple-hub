using System.Buffers.Binary;
using System.Text;
using Shouldly;
using TroubleCouple.Application.Clips;

namespace TroubleCouple.Application.Tests.Clips;

/// <summary>D31: uploads are checked to be mp4 and their length is read from the file itself.</summary>
public sealed class Mp4InfoTests
{
    private static byte[] Box(string type, byte[] body)
    {
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        body.CopyTo(box, 8);
        return box;
    }

    /// <summary>A movie header, version 0: timescale and duration are 32-bit.</summary>
    private static byte[] Mvhd(uint timescale, uint duration)
    {
        var body = new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(12), timescale);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(16), duration);
        return Box("mvhd", body);
    }

    internal static byte[] Mp4(uint timescale = 1000, uint duration = 28_400) =>
        [.. Box("ftyp", Encoding.ASCII.GetBytes("isom\0\0\u0002\0isomiso2avc1mp41")), .. Box("free", new byte[16]), .. Box("moov", Mvhd(timescale, duration)), .. Box("mdat", new byte[64])];

    [Fact]
    public void An_mp4_is_recognised_and_its_length_read_from_the_movie_header()
    {
        using var file = new MemoryStream(Mp4());

        var info = Mp4Info.Read(file);

        info.ShouldNotBeNull().DurationSec.ShouldBe(28);
    }

    [Fact]
    public void A_file_that_is_not_mp4_is_refused()
    {
        using var file = new MemoryStream(Encoding.ASCII.GetBytes("RIFF....AVI LIST this is an avi file, not mp4"));

        Mp4Info.Read(file).ShouldBeNull();
    }

    [Fact]
    public void An_mp4_without_a_movie_header_still_counts_with_an_unknown_length()
    {
        byte[] noMoov = [.. Box("ftyp", Encoding.ASCII.GetBytes("isom\0\0\u0002\0isom")), .. Box("mdat", new byte[32])];
        using var file = new MemoryStream(noMoov);

        Mp4Info.Read(file).ShouldNotBeNull().DurationSec.ShouldBe(0);
    }
}
