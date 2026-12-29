using System.Buffers.Binary;
using CoreBoy.memory.cart.rtc;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class RealTimeClockPersistenceTests
{
    private const long Start = 1_700_000_000_000;
    private const long OverflowSeconds = 512L * 24 * 60 * 60;

    [Fact]
    public void SerializeDoesNotChangeLatchOrHaltAndUsesCaptureTime()
    {
        var clock = new FakeClock(Start);
        var rtc = new RealTimeClock(clock);
        Advance(rtc, clock, 90_000);
        rtc.Latch();
        clock.Now += 30_000;

        var before = rtc.Serialize();
        var after = rtc.Serialize();

        Assert.Equal(before, after);
        Assert.Equal(30, rtc.GetSeconds());
        Assert.Equal(1, rtc.GetMinutes());
        Assert.Equal(0, before[11]);
        Assert.Equal((Start + 120_000) / 1000, before[10]);
        Assert.Equal((Start + 120_000) % 1000, before[11]);
        Assert.False(rtc.IsHalt());
        Assert.True(rtc.IsLatched());

        rtc.Unlatch();
        clock.Now += 60_000;
        rtc.SetHalt(true);
        var haltSnapshot = rtc.Serialize();
        Assert.True(rtc.IsHalt());
        Assert.Equal(haltSnapshot, rtc.Serialize());
        Assert.Equal(HaltFlag, haltSnapshot[13] & HaltFlag);
        Assert.Equal(0, haltSnapshot[13] & LatchedFlag);
        Assert.Equal(0, haltSnapshot[17]);
        Assert.Equal(0, haltSnapshot[18]);
        Assert.NotEqual(0, haltSnapshot[19] + haltSnapshot[20]);
    }

    [Fact]
    public void BatteryAndSaveStateRestoreAtLaterTimeWithoutChangingVisibleValues()
    {
        var sourceClock = new FakeClock(Start);
        var source = new RealTimeClock(sourceClock);
        Advance(source, sourceClock, 3_661_000);
        source.Latch();
        sourceClock.Now += 120_000;
        var batterySnapshot = source.Serialize();

        var restoredClock = new FakeClock(Start + 86_400_000);
        var restored = new RealTimeClock(restoredClock);
        Assert.True(restored.TryDeserialize(batterySnapshot));
        Assert.Equal(source.GetSeconds(), restored.GetSeconds());
        Assert.Equal(source.GetMinutes(), restored.GetMinutes());
        Assert.Equal(source.GetHours(), restored.GetHours());
        Assert.Equal(source.GetDayCounter(), restored.GetDayCounter());
        Assert.True(restored.IsLatched());
        Assert.False(restored.IsHalt());

        // Battery time continues after a restart while an active latch stays fixed.
        restoredClock.Now += 60_000;
        Assert.Equal(source.GetSeconds(), restored.GetSeconds());
        restored.Unlatch();
        Assert.Equal(0, restored.GetSeconds());
        Assert.Equal(1, restored.GetMinutes());
        Assert.Equal(1, restored.GetDayCounter());

        var stateWriter = new StateWriter();
        restored.SaveState(stateWriter);
        var stateClock = new FakeClock(restoredClock.Now + 7_200_000);
        var stateRestored = new RealTimeClock(stateClock);
        stateRestored.LoadState(new StateReader(stateWriter.ToArray()));

        Assert.Equal(restored.GetSeconds(), stateRestored.GetSeconds());
        Assert.Equal(restored.GetMinutes(), stateRestored.GetMinutes());
        Assert.Equal(restored.GetHours(), stateRestored.GetHours());
        Assert.Equal(restored.GetDayCounter(), stateRestored.GetDayCounter());
        Assert.False(stateRestored.IsLatched());
        stateClock.Now += 30_000;
        Assert.Equal((restored.GetSeconds() + 30) % 60, stateRestored.GetSeconds());
    }

    [Fact]
    public void HaltUnlatchAndOverflowRoundTripThroughSaveState()
    {
        var sourceClock = new FakeClock(Start);
        var source = new RealTimeClock(sourceClock);
        Advance(source, sourceClock, OverflowSeconds * 1000 + 12_345);
        Assert.True(source.IsCounterOverflow());
        source.Latch();
        source.SetHalt(true);
        source.ClearCounterOverflow();
        source.SetSeconds(17);
        source.SetMinutes(34);
        source.SetHours(5);
        source.SetDayCounter(511);
        source.ClearCounterOverflow();

        var writer = new StateWriter();
        source.SaveState(writer);
        var restoredClock = new FakeClock(Start + 999_000_000);
        var restored = new RealTimeClock(restoredClock);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.True(restored.IsHalt());
        Assert.True(restored.IsLatched());
        Assert.False(restored.IsCounterOverflow());
        Assert.Equal(17, restored.GetSeconds());
        Assert.Equal(34, restored.GetMinutes());
        Assert.Equal(5, restored.GetHours());
        Assert.Equal(511, restored.GetDayCounter());

        restored.SetHalt(false);
        restored.Unlatch();
        Assert.False(restored.IsHalt());
        Assert.False(restored.IsLatched());
        var afterUnlatch = restored.Serialize();
        Assert.Equal(0, afterUnlatch[13] & (HaltFlag | LatchedFlag));
        Assert.All(afterUnlatch.Skip(17).Take(2), value => Assert.Equal(0, value));
        Assert.All(afterUnlatch.Skip(19).Take(6), value => Assert.Equal(0, value));
    }

    [Fact]
    public void HaltAndUnhaltKeepActiveLatchTimestamp()
    {
        var clock = new FakeClock(Start);
        var rtc = new RealTimeClock(clock);
        Advance(rtc, clock, 90_000);
        rtc.Latch();
        var latchSnapshot = rtc.Serialize();
        var latchTime = latchSnapshot[17] * 1000 + latchSnapshot[18];

        clock.Now += 30_000;
        rtc.SetHalt(true);
        Assert.Equal(latchTime, rtc.Serialize()[17] * 1000 + rtc.Serialize()[18]);
        var haltedSeconds = rtc.GetSeconds();
        Advance(rtc, clock, 60_000);
        Assert.Equal(haltedSeconds, rtc.GetSeconds());

        rtc.SetHalt(false);
        Assert.True(rtc.IsLatched());
        Assert.Equal(latchTime, rtc.Serialize()[17] * 1000 + rtc.Serialize()[18]);
        Assert.Equal(haltedSeconds, rtc.GetSeconds());
        rtc.Unlatch();
        Assert.Equal(haltedSeconds + 30, rtc.GetSeconds());
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(15, 0)]
    [InlineData(17, Start / 1000 - 1)]
    [InlineData(19, 1)]
    [InlineData(21, 60)]
    [InlineData(24, 1)]
    public void ExtendedBatteryRejectsInvalidTimestampsAndHaltFields(int index, long value)
    {
        var clock = new FakeClock(Start);
        var rtc = new RealTimeClock(clock);
        Advance(rtc, clock, 10_000);
        var data = rtc.Serialize();
        data[index] = value;
        if (index == 17)
        {
            data[13] |= LatchedFlag;
        }

        Assert.False(rtc.TryDeserialize(data));
        Assert.Equal(10, rtc.GetSeconds());
    }

    [Fact]
    public void ExtendedBatteryRejectsRegisterLatchAndOverflowInconsistencies()
    {
        var clock = new FakeClock(Start);
        var rtc = new RealTimeClock(clock);
        Advance(rtc, clock, 10_000);
        var valid = rtc.Serialize();

        var badRegisters = (long[])valid.Clone();
        badRegisters[5]++;
        Assert.False(rtc.TryDeserialize(badRegisters));

        var badLatch = (long[])valid.Clone();
        badLatch[13] |= LatchedFlag;
        Assert.False(rtc.TryDeserialize(badLatch));

        var badOverflow = (long[])valid.Clone();
        badOverflow[13] |= OverflowFlag;
        Assert.False(rtc.TryDeserialize(badOverflow));

        var badFlags = (long[])valid.Clone();
        badFlags[13] = 8;
        Assert.False(rtc.TryDeserialize(badFlags));
    }

    [Fact]
    public void SaveStateRejectsInvalidRelativeTimestampsWithoutChangingClock()
    {
        var sourceClock = new FakeClock(Start);
        var source = new RealTimeClock(sourceClock);
        Advance(source, sourceClock, 10_000);
        var writer = new StateWriter();
        source.SaveState(writer);
        var bytes = writer.ToArray();
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(10 * 8), 1);

        var restoredClock = new FakeClock(Start + 50_000);
        var restored = new RealTimeClock(restoredClock);
        Assert.Throws<InvalidDataException>(() => restored.LoadState(new StateReader(bytes)));
        Assert.Equal(0, restored.GetSeconds());
    }

    [Fact]
    public void LegacyBatteryAndStateRemainReadable()
    {
        var legacy = new long[11];
        legacy[0] = 12;
        legacy[1] = 34;
        legacy[2] = 5;
        legacy[3] = 6;
        legacy[4] = 1;
        legacy[10] = Start / 1000;
        var clock = new FakeClock(Start + 60_000);
        var rtc = new RealTimeClock(clock);
        Assert.True(rtc.TryDeserialize(legacy));
        Assert.Equal(12, rtc.GetSeconds());
        Assert.Equal(35, rtc.GetMinutes());
        Assert.Equal(5, rtc.GetHours());
        Assert.Equal(262, rtc.GetDayCounter());
        Assert.False(rtc.IsHalt());
        Assert.False(rtc.IsLatched());

        var writer = new StateWriter();
        writer.WriteInt64(123);
        writer.WriteInt64(-60_000);
        writer.WriteBool(false);
        writer.WriteBool(false);
        writer.WriteInt64(0);
        writer.WriteInt32(0);
        writer.WriteInt32(0);
        writer.WriteInt32(0);
        writer.WriteInt32(0);
        var legacyRtc = new RealTimeClock(new FakeClock(Start));
        legacyRtc.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(3, legacyRtc.GetSeconds());
        Assert.Equal(3, legacyRtc.GetMinutes());
    }

    private const long HaltFlag = 1;
    private const long LatchedFlag = 2;
    private const long OverflowFlag = 4;

    private static void Advance(RealTimeClock rtc, FakeClock clock, long milliseconds)
    {
        clock.Now += milliseconds;
        _ = rtc.GetSeconds();
    }

    private sealed class FakeClock : IClock
    {
        internal FakeClock(long now) => Now = now;

        internal long Now { get; set; }

        public long CurrentTimeMillis() => Now;
    }
}
