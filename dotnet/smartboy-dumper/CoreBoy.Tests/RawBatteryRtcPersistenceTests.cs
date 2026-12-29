using System.Buffers.Binary;
using System.Security.Cryptography;
using CoreBoy.memory.cart.battery;
using CoreBoy.memory.cart.rtc;

namespace CoreBoy.Tests;

public sealed class RawBatteryRtcPersistenceTests : IDisposable
{
    private const long Start = 1_700_000_000_000;
    private readonly string _directory = Path.Combine(AppContext.BaseDirectory, "rtc-test-" + Guid.NewGuid());
    private readonly string _romPath;

    public RawBatteryRtcPersistenceTests()
    {
        Directory.CreateDirectory(_directory);
        _romPath = Path.Combine(_directory, "game.gb");
        File.WriteAllBytes(_romPath, new byte[0x8000]);
    }

    [Fact]
    public void RtcSidecarRoundTripsWithoutChangingPureSramFile()
    {
        var battery = new RawBattery(_romPath);
        var ram = new[] { 0, 1, 127, 128, 255 };
        var clock = new FakeClock(Start);
        var rtc = new RealTimeClock(clock);
        clock.Now += 65_432;
        rtc.Latch();
        var snapshot = rtc.Serialize();

        battery.SaveRamWithClock(ram, snapshot);

        var savePath = Path.ChangeExtension(_romPath, ".sav");
        var rtcPath = savePath + ".rtc";
        Assert.Equal(new byte[] { 0, 1, 127, 128, 255 }, File.ReadAllBytes(savePath));
        Assert.Equal(246, new FileInfo(rtcPath).Length);
        var header = File.ReadAllBytes(rtcPath);
        Assert.Equal("CBRT"u8.ToArray(), header.Take(4).ToArray());
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4, 2)));
        Assert.Equal(25, BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(6, 4)));
        Assert.Equal(5, BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(10, 4)));
        Assert.Equal(SHA256.HashData(File.ReadAllBytes(savePath)), header.Skip(14).Take(32).ToArray());

        var restoredRam = new int[ram.Length];
        var restoredClock = new long[25];
        new RawBattery(_romPath).LoadRamWithClock(restoredRam, restoredClock);
        Assert.Equal(ram, restoredRam);
        Assert.Equal(snapshot, restoredClock);

        var loadedClock = new FakeClock(Start + 100_000);
        var loadedRtc = new RealTimeClock(loadedClock);
        Assert.True(loadedRtc.TryDeserialize(restoredClock));
        Assert.Equal(rtc.GetSeconds(), loadedRtc.GetSeconds());
        Assert.True(loadedRtc.IsLatched());
    }

    [Fact]
    public void PureSramFileStillLoadsWithoutSidecar()
    {
        var savePath = Path.ChangeExtension(_romPath, ".sav");
        File.WriteAllBytes(savePath, new byte[] { 9, 8, 7 });
        var ram = new[] { -1, -1, -1, -1 };
        var clockData = new long[25];

        new RawBattery(_romPath).LoadRamWithClock(ram, clockData);

        Assert.Equal(new[] { 9, 8, 7, -1 }, ram);
        Assert.All(clockData, value => Assert.Equal(0, value));
    }

    [Fact]
    public void MissingCorruptOrMismatchedSidecarIsIgnored()
    {
        var battery = new RawBattery(_romPath);
        var ram = new[] { 1, 2, 3 };
        var snapshot = new RealTimeClock(new FakeClock(Start)).Serialize();
        battery.SaveRamWithClock(ram, snapshot);
        var rtcPath = Path.ChangeExtension(_romPath, ".sav") + ".rtc";
        var original = File.ReadAllBytes(rtcPath);

        File.WriteAllBytes(rtcPath, original.Take(100).ToArray());
        AssertSidecarIgnored(ram, snapshot);

        var corrupt = (byte[])original.Clone();
        corrupt[14] ^= 0xff;
        File.WriteAllBytes(rtcPath, corrupt);
        AssertSidecarIgnored(ram, snapshot);

        File.WriteAllBytes(rtcPath, original);
        File.WriteAllBytes(Path.ChangeExtension(_romPath, ".sav"), new byte[] { 9, 9, 9, 9, 9 });
        AssertSidecarIgnored(new[] { 9, 9, 9, 9, 9 }, snapshot);
    }

    [Fact]
    public void InvalidClockDataOnlyWritesSramAndLeavesExistingSidecarUntouched()
    {
        var battery = new RawBattery(_romPath);
        var ram = new[] { 4, 5, 6 };
        var valid = new RealTimeClock(new FakeClock(Start)).Serialize();
        battery.SaveRamWithClock(ram, valid);
        var rtcPath = Path.ChangeExtension(_romPath, ".sav") + ".rtc";
        var before = File.ReadAllBytes(rtcPath);

        battery.SaveRamWithClock(new[] { 7, 8, 9 }, new long[11]);

        Assert.Equal(new byte[] { 7, 8, 9 }, File.ReadAllBytes(Path.ChangeExtension(_romPath, ".sav")));
        Assert.Equal(before, File.ReadAllBytes(rtcPath));
    }

    private void AssertSidecarIgnored(int[] expectedRam, long[] snapshot)
    {
        var ram = new int[expectedRam.Length];
        var clockData = new long[25];
        new RawBattery(_romPath).LoadRamWithClock(ram, clockData);
        Assert.Equal(expectedRam, ram);
        Assert.All(clockData, value => Assert.Equal(0, value));
        _ = snapshot;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private sealed class FakeClock : IClock
    {
        internal FakeClock(long now) => Now = now;
        internal long Now { get; set; }
        public long CurrentTimeMillis() => Now;
    }
}
