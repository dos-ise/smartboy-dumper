using CoreBoy.controller;
using CoreBoy.gpu;
using CoreBoy.memory.cart;
using CoreBoy.serial;
using CoreBoy.sound;

namespace CoreBoy.Tests;

public sealed class PostBootRegistersTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"coreboy-postboot-{Guid.NewGuid():N}");

    public PostBootRegistersTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void GbcPostBootRegistersMatchHardware()
    {
        var gameboy = CreateGameboy(0x80);

        var registers = gameboy.Cpu.Registers;
        Assert.Equal(0x1180, registers.AF);
        Assert.Equal(0x0000, registers.BC);
        Assert.Equal(0xff56, registers.DE);
        Assert.Equal(0x000d, registers.HL);
        Assert.Equal(0xfffe, registers.SP);
        Assert.Equal(0x0100, registers.PC);
    }

    [Fact]
    public void DmgPostBootRegistersMatchHardware()
    {
        var gameboy = CreateGameboy(0x00);

        var registers = gameboy.Cpu.Registers;
        Assert.Equal(0x01b0, registers.AF);
        Assert.Equal(0x0013, registers.BC);
        Assert.Equal(0x00d8, registers.DE);
        Assert.Equal(0x014d, registers.HL);
        Assert.Equal(0xfffe, registers.SP);
        Assert.Equal(0x0100, registers.PC);
    }

    [Fact]
    public void UniversalRomUsesGbcRegistersWhenForcedToDmg()
    {
        var path = WriteRom(0x80);
        var options = new GameboyOptions(path) { ForceDmg = true, DisableBatterySaves = true };
        var gameboy = new Gameboy(options, new Cartridge(options), new NullDisplay(),
            new NullController(), new NullSoundOutput(), new NullSerialEndpoint());

        Assert.Equal(0x014d, gameboy.Cpu.Registers.HL);
    }

    private Gameboy CreateGameboy(byte gbcFlag)
    {
        var path = WriteRom(gbcFlag);
        var options = new GameboyOptions(path) { DisableBatterySaves = true };
        return new Gameboy(options, new Cartridge(options), new NullDisplay(),
            new NullController(), new NullSoundOutput(), new NullSerialEndpoint());
    }

    private string WriteRom(byte gbcFlag)
    {
        var path = Path.Combine(_directory, $"{gbcFlag:X2}.gb");
        if (!File.Exists(path))
        {
            var rom = new byte[0x8000];
            rom[0x100] = 0x00;
            rom[0x143] = gbcFlag;
            rom[0x147] = 0x00;
            rom[0x148] = 0x00;
            rom[0x149] = 0x00;
            File.WriteAllBytes(path, rom);
        }

        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
