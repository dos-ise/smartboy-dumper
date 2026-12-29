using CoreBoy.memory.cart;
using CoreBoy.memory.cart.battery;
using CoreBoy.memory.cart.type;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class CartridgeSaveStateTests
{
    [Fact]
    public void StateWriterPreservesLatin1Title()
    {
        var writer = new StateWriter();
        writer.WriteString("A\u00e9B", 15);
        var reader = new StateReader(writer.ToArray());

        Assert.Equal("A\u00e9B", reader.ReadString(15));
        reader.EnsureEnd();
    }

    [Fact]
    public void Mbc1BankZeroWritesSelectBankOneAndSurviveStateRoundTrip()
    {
        var rom = new int[64 * 0x4000];
        for (var bank = 0; bank < 64; bank++)
        {
            rom[bank * 0x4000] = bank;
            rom[bank * 0x4000 + 1] = 0x80 + bank;
        }

        var mapper = new Mbc1(rom, CartridgeType.ROM_MBC1, new NullBattery(), 64, 0);
        mapper.SetByte(0x2000, 2);
        Assert.Equal(2, mapper.GetByte(0x4000));

        mapper.SetByte(0x2000, 0);
        Assert.Equal(1, mapper.GetByte(0x4000));
        var writer = new StateWriter();
        mapper.SaveState(writer);

        var restored = new Mbc1(rom, CartridgeType.ROM_MBC1, new NullBattery(), 64, 0);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(1, restored.GetByte(0x4000));
        Assert.Equal(0x81, restored.GetByte(0x4001));

        restored.SetByte(0x4000, 1);
        restored.SetByte(0x2000, 3);
        Assert.Equal(0x23, restored.GetByte(0x4000));
        restored.SetByte(0x4000, 0);
        Assert.Equal(3, restored.GetByte(0x4000));
    }

    [Fact]
    public void Mbc1LoadRejectsUnreachableZeroBankSelection()
    {
        var writer = new StateWriter();
        writer.WriteInt32(0x20);
        writer.WriteInt32(0);
        writer.WriteInt32(0);
        writer.WriteBool(false);
        var mapper = new Mbc1(new int[64 * 0x4000], CartridgeType.ROM_MBC1,
            new NullBattery(), 64, 0);

        Assert.Throws<InvalidDataException>(() => mapper.LoadState(new StateReader(writer.ToArray())));
    }

    [Fact]
    public void Mbc2BankZeroWritesSelectBankOneAndRoundTrip()
    {
        var rom = new int[16 * 0x4000];
        rom[0x4000] = 0x11;
        rom[0x8000] = 0x22;
        var mapper = new Mbc2(rom, CartridgeType.ROM_MBC2, new NullBattery(), 16);
        mapper.SetByte(0x3100, 0);
        Assert.Equal(0x11, mapper.GetByte(0x4000));
        mapper.SetByte(0x3100, 2);

        var restored = new Mbc2(rom, CartridgeType.ROM_MBC2, new NullBattery(), 16);
        var writer = new StateWriter();
        mapper.SaveState(writer);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(0x22, restored.GetByte(0x4000));
    }

    [Fact]
    public void Mbc5RestoresNineBitBankSelection()
    {
        var mapper = new Mbc5(new int[0x8000], CartridgeType.ROM_MBC5, new NullBattery(), 2, 0);
        mapper.SetByte(0x2000, 2);
        mapper.SetByte(0x3000, 1);
        var writer = new StateWriter();
        mapper.SaveState(writer);

        var restored = new Mbc5(new int[0x8000], CartridgeType.ROM_MBC5, new NullBattery(), 2, 0);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(0xff, restored.GetByte(0x4000));
    }
}
