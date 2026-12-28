using System.Security.Cryptography;
using CoreBoy.state;

namespace CoreBoy.Tests;

public class SaveStateFormatTests
{
    [Fact]
    public void RoundTripPreservesHeaderAndSections()
    {
        var hash = SHA256.HashData(new byte[] { 1, 2, 3 });
        var data = SaveStateFormat.Write(new SaveStateHeader
        {
            RomSha256 = hash,
            RomSize = 32768,
            Title = "TEST GAME",
            CartridgeType = 0x1b,
            MapperId = 1,
            CgbFlag = 0x80,
            CreatedUtcTicks = 123456,
            EmulatedTicks = 789
        }, writer =>
        {
            writer.WriteSection(SaveStateFormat.SectionCpu, section => section.WriteInt32(0x12345678));
            writer.WriteSection(SaveStateFormat.SectionMmu, section => section.WriteByteIntArray(new[] { 0, 1, 127, 128, 255 }));
        });

        var parsed = SaveStateFile.Parse(data);

        Assert.Equal(hash, parsed.Header.RomSha256);
        Assert.Equal("TEST GAME", parsed.Header.Title);
        Assert.Equal(123456, parsed.Header.CreatedUtcTicks);
        Assert.Equal(0x12345678, parsed.OpenSection(SaveStateFormat.SectionCpu).ReadInt32());
        var restored = new int[5];
        var reader = parsed.OpenSection(SaveStateFormat.SectionMmu);
        reader.ReadByteIntArrayInto(restored, 0, restored.Length);
        reader.EnsureEnd();
        Assert.Equal(new[] { 0, 1, 127, 128, 255 }, restored);
    }

    [Fact]
    public void RejectsDamagedChecksum()
    {
        var data = SaveStateFormat.Write(Header(), writer => writer.WriteSection(SaveStateFormat.SectionCpu, section => section.WriteByte(1)));
        data[100] ^= 0x80;

        Assert.Equal(SaveStateFormat.DamagedMessage, Assert.Throws<InvalidDataException>(() => SaveStateFile.Parse(data)).Message);
    }

    [Fact]
    public void RejectsTrailingDataAndTruncation()
    {
        var data = SaveStateFormat.Write(Header(), _ => { });
        Assert.Throws<InvalidDataException>(() => SaveStateFile.Parse(data.Take(data.Length - 1).ToArray()));
        Assert.Throws<InvalidDataException>(() => SaveStateFile.Parse(data.Concat(new byte[] { 0 }).ToArray()));
    }

    [Fact]
    public void RejectsNewerVersion()
    {
        var data = SaveStateFormat.Write(Header(), _ => { });
        data[5] = 2;

        Assert.Equal(SaveStateFormat.UnsupportedVersionMessage,
            Assert.Throws<InvalidDataException>(() => SaveStateFile.Parse(data)).Message);
    }

    [Fact]
    public void ReaderRejectsInvalidValues()
    {
        Assert.Throws<InvalidDataException>(() => new StateReader(new byte[] { 2 }).ReadBool());
        Assert.Throws<InvalidDataException>(() => new StateReader(BitConverter.GetBytes(-1)).ReadCount(10));
        Assert.Throws<InvalidDataException>(() => new StateReader(new byte[] { 1, 2 }, 1, 1).EnsureEnd());
        Assert.Throws<ArgumentOutOfRangeException>(() => new StateReader(new byte[4], 3, 2));
    }

    private static SaveStateHeader Header() => new()
    {
        RomSha256 = new byte[32],
        RomSize = 32768,
        Title = "TEST"
    };
}
