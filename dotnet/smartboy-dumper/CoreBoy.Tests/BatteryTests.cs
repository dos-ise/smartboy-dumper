using CoreBoy.memory.cart.battery;

namespace CoreBoy.Tests;

public sealed class BatteryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "coreboy-battery-" + Guid.NewGuid());

    public BatteryTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void RawBatteryRoundTripsSramBesideRom()
    {
        var romPath = Path.Combine(_directory, "game.gb");
        File.WriteAllBytes(romPath, new byte[0x8000]);
        var battery = new RawBattery(romPath);
        var ram = new[] { 0, 1, 127, 128, 255 };

        battery.SaveRam(ram);
        var restored = new int[ram.Length];
        new RawBattery(romPath).LoadRam(restored);

        Assert.Equal(ram, restored);
        Assert.Equal(new byte[] { 0, 1, 127, 128, 255 }, File.ReadAllBytes(Path.ChangeExtension(romPath, ".sav")));
        Assert.False(File.Exists(romPath + ".sav.tmp"));
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
