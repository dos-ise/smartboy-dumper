using CoreBoy.memory.cart;
using CoreBoy.memory.cart.battery;
using CoreBoy.memory.cart.rtc;
using CoreBoy.memory.cart.type;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class Mbc3PersistenceTests
{
    private const long Start = 1_700_000_000_000;

    [Fact]
    public void StateRoundTripPreservesMapperAndAllValidRamRtcRegisters()
    {
        var rom = new int[2 * 0x4000];
        rom[0] = 0x11;
        rom[0x4000] = 0x42;
        var clock = new FakeClock(Start);
        var mapper = new Mbc3(rom, CartridgeType.ROM_MBC3_TIMER_RAM_BATTERY,
            new NullBattery(), 2, 4, clock);
        mapper.SetByte(0x0000, 0x0a);
        mapper.SetByte(0x2000, 0);
        mapper.SetByte(0xa000, 0x5a);
        mapper.SetByte(0x4000, 0x08);
        clock.Now += 12_345;
        Assert.Equal(12, mapper.GetByte(0xa000));

        mapper.SetByte(0x4000, 0x0c);
        mapper.SetByte(0xa000, 0x40);
        mapper.SetByte(0x6000, 0x00);
        mapper.SetByte(0x6000, 0x01);

        var sramWriter = new StateWriter();
        mapper.SaveSramState(sramWriter);
        var mapperWriter = new StateWriter();
        mapper.SaveState(mapperWriter);
        var rtcWriter = new StateWriter();
        mapper.SaveRtcState(rtcWriter);

        // The state layout uses Int32 for both bank selectors, including 0x0c.
        Assert.Equal(11, mapperWriter.Length);
        var restoredClock = new FakeClock(Start + 5_000_000);
        var restored = new Mbc3(rom, CartridgeType.ROM_MBC3_TIMER_RAM_BATTERY,
            new NullBattery(), 2, 4, restoredClock);
        restored.LoadSramState(new StateReader(sramWriter.ToArray()));
        restored.LoadState(new StateReader(mapperWriter.ToArray()));
        restored.LoadRtcState(new StateReader(rtcWriter.ToArray()));

        Assert.Equal(0x42, restored.GetByte(0x4000));
        restored.SetByte(0x4000, 0x00);
        Assert.Equal(0x5a, restored.GetByte(0xa000));
        restored.SetByte(0x4000, 0x08);
        Assert.Equal(12, restored.GetByte(0xa000));
        restored.SetByte(0x4000, 0x0c);
        Assert.Equal(0x40, restored.GetByte(0xa000));
    }

    [Fact]
    public void StateReaderRejectsZeroRomBank()
    {
        var rom = new int[2 * 0x4000];
        rom[0] = 0x11;
        rom[0x4000] = 0x42;
        var mapper = new Mbc3(rom, CartridgeType.ROM_MBC3,
            new NullBattery(), 2, 1, new FakeClock(Start));
        mapper.SetByte(0x2000, 1);
        var writer = new StateWriter();
        writer.WriteInt32(0);
        writer.WriteInt32(0);
        writer.WriteBool(false);
        writer.WriteByte(0xff);
        writer.WriteBool(false);

        Assert.Throws<InvalidDataException>(() => mapper.LoadState(new StateReader(writer.ToArray())));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x0c)]
    public void StateReaderAcceptsBoundaryRamRtcBank(int bank)
    {
        var writer = new StateWriter();
        writer.WriteInt32(1);
        writer.WriteInt32(bank);
        writer.WriteBool(false);
        writer.WriteByte(0xff);
        writer.WriteBool(false);
        var mapper = new Mbc3(new int[0x8000], CartridgeType.ROM_MBC3,
            new NullBattery(), 2, 1, new FakeClock(Start));

        mapper.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(0, mapper.GetByte(0x4000));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x100)]
    public void StateReaderRejectsInvalidRamRtcBank(int bank)
    {
        var writer = new StateWriter();
        writer.WriteInt32(1);
        writer.WriteInt32(bank);
        writer.WriteBool(false);
        writer.WriteByte(0xff);
        writer.WriteBool(false);
        var mapper = new Mbc3(new int[0x8000], CartridgeType.ROM_MBC3,
            new NullBattery(), 2, 1, new FakeClock(Start));

        Assert.Throws<InvalidDataException>(() => mapper.LoadState(new StateReader(writer.ToArray())));
    }

    [Theory]
    [InlineData(0x04)]
    [InlineData(0x07)]
    [InlineData(0x0d)]
    public void UnusedRamRtcSelectionsReadAsOpenBus(int bank)
    {
        var mapper = new Mbc3(new int[0x8000], CartridgeType.ROM_MBC3_TIMER_RAM_BATTERY,
            new NullBattery(), 2, 1, new FakeClock(Start));
        mapper.SetByte(0x0000, 0x0a);
        mapper.SetByte(0x4000, 0);
        mapper.SetByte(0xa000, 0x5a);

        mapper.SetByte(0x4000, bank);
        Assert.Equal(0xff, mapper.GetByte(0xa000));
        mapper.SetByte(0x4000, 0);
        Assert.Equal(0x5a, mapper.GetByte(0xa000));
    }

    [Fact]
    public void ConstructorKeepsFreshClockWhenBatteryDataIsInvalid()
    {
        var battery = new InvalidClockBattery();
        var clock = new FakeClock(Start);
        var mapper = new Mbc3(new int[0x8000], CartridgeType.ROM_MBC3_TIMER_BATTERY,
            battery, 2, 1, clock);
        mapper.SetByte(0x4000, 0x08);

        Assert.Equal(0, mapper.GetByte(0xa000));
        clock.Now += 12_000;
        Assert.Equal(12, mapper.GetByte(0xa000));
        Assert.Equal(25, battery.LoadedClockData.Length);
    }

    [Fact]
    public void ConstructorRestoresBatteryClockAndMbcLatchState()
    {
        var sourceClock = new FakeClock(Start);
        var source = new RealTimeClock(sourceClock);
        sourceClock.Now += 10_000;
        source.Latch();
        sourceClock.Now += 20_000;
        var snapshot = source.Serialize();

        var battery = new SnapshotBattery(snapshot);
        var restoredClock = new FakeClock(Start + 100_000);
        var restored = new Mbc3(new int[0x8000], CartridgeType.ROM_MBC3_TIMER_BATTERY,
            battery, 2, 1, restoredClock);
        restored.SetByte(0x4000, 0x08);
        Assert.Equal(10, restored.GetByte(0xa000));

        // The loaded latch remains active until the MBC3 latch sequence unlatches it.
        restored.SetByte(0x6000, 0x00);
        restored.SetByte(0x6000, 0x01);
        restoredClock.Now += 5_000;
        Assert.Equal(45, restored.GetByte(0xa000));
    }

    private sealed class FakeClock : IClock
    {
        internal FakeClock(long now) => Now = now;
        internal long Now { get; set; }
        public long CurrentTimeMillis() => Now;
    }

    private sealed class InvalidClockBattery : IBattery
    {
        internal long[] LoadedClockData { get; private set; } = Array.Empty<long>();

        public void LoadRam(int[] ram) { }
        public void SaveRam(int[] ram) { }
        public void SaveRamWithClock(int[] ram, long[] clockData) { }

        public void LoadRamWithClock(int[] ram, long[] clockData)
        {
            LoadedClockData = clockData;
            Array.Fill(clockData, -1);
        }
    }

    private sealed class SnapshotBattery : IBattery
    {
        private readonly long[] _snapshot;
        internal SnapshotBattery(long[] snapshot) => _snapshot = snapshot;

        public void LoadRam(int[] ram) { }
        public void SaveRam(int[] ram) { }
        public void SaveRamWithClock(int[] ram, long[] clockData) { }

        public void LoadRamWithClock(int[] ram, long[] clockData)
        {
            Array.Copy(_snapshot, clockData, Math.Min(_snapshot.Length, clockData.Length));
        }
    }
}
