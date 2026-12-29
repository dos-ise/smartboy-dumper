using System;
using System.IO;

namespace CoreBoy.memory.cart.rtc
{
    public class RealTimeClock
    {
        private const int SecondsPerDay = 24 * 60 * 60;
        private const int DaysPerOverflow = 512;
        private const long OverflowSeconds = (long)SecondsPerDay * DaysPerOverflow;

        // Battery data starts with the original eleven values. Version 1 adds
        // the complete state and absolute timestamps; version 0 may be padded
        // with zeroes for callers that allocate the extended buffer.
        private const int LegacyClockDataLength = 11;
        private const int MillisClockDataLength = 12;
        private const int ExtendedClockDataLength = 25;
        private const long ExtendedClockDataVersion = 1;
        private const long StateDataVersion = 2;
        private const long HaltFlag = 1;
        private const long LatchedFlag = 2;
        private const long OverflowFlag = 4;
        private const long AllowedFlags = HaltFlag | LatchedFlag | OverflowFlag;
        private const int LegacyStateLength = 42;

        private readonly IClock _clock;
        private long _offsetSec;
        private long _clockStart;
        private bool _halt;
        private long _latchStart;
        private long _haltStart;
        private int _haltSeconds;
        private int _haltMinutes;
        private int _haltHours;
        private int _haltDays;

        public RealTimeClock(IClock clock)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _clockStart = clock.CurrentTimeMillis();
        }

        public void Latch()
        {
            _latchStart = _clock.CurrentTimeMillis();
        }

        public void Unlatch()
        {
            _latchStart = 0;
        }

        internal bool IsLatched() => _latchStart != 0;

        public int GetSeconds() => (int)(ClockTimeInSec() % 60);

        public int GetMinutes() => (int)(ClockTimeInSec() % 3600 / 60);

        public int GetHours() => (int)(ClockTimeInSec() % SecondsPerDay / 3600);

        public int GetDayCounter() => (int)(ClockTimeInSec() / SecondsPerDay % DaysPerOverflow);

        public bool IsHalt() => _halt;

        public bool IsCounterOverflow() => ClockTimeInSec() >= OverflowSeconds;

        public void SetSeconds(int seconds)
        {
            if (!_halt || seconds < 0 || seconds >= 60)
            {
                return;
            }

            _offsetSec = _offsetSec - _offsetSec % 60 + seconds;
            SynchronizeHaltFields();
        }

        public void SetMinutes(int minutes)
        {
            if (!_halt || minutes < 0 || minutes >= 60)
            {
                return;
            }

            _offsetSec = _offsetSec - _offsetSec % 3600 + minutes * 60 + _offsetSec % 60;
            SynchronizeHaltFields();
        }

        public void SetHours(int hours)
        {
            if (!_halt || hours < 0 || hours >= 24)
            {
                return;
            }

            _offsetSec = _offsetSec - _offsetSec % SecondsPerDay + hours * 3600 +
                         _offsetSec % SecondsPerDay % 3600;
            SynchronizeHaltFields();
        }

        public void SetDayCounter(int dayCounter)
        {
            if (!_halt || dayCounter < 0 || dayCounter >= DaysPerOverflow)
            {
                return;
            }

            var overflowCycles = _offsetSec / OverflowSeconds;
            var timeOfDay = _offsetSec % OverflowSeconds % SecondsPerDay;
            _offsetSec = overflowCycles * OverflowSeconds + dayCounter * SecondsPerDay + timeOfDay;
            SynchronizeHaltFields();
        }

        public void SetHalt(bool halt)
        {
            if (halt && !_halt)
            {
                var now = _clock.CurrentTimeMillis();
                _offsetSec = ClockTimeAt(now);
                _haltStart = now;
                _halt = true;
                SynchronizeHaltFields();
            }
            else if (!halt && _halt)
            {
                var now = _clock.CurrentTimeMillis();
                _clockStart = now;
                _haltStart = 0;
                _halt = false;
                _clockStart = now;
                _offsetSec = ClockTimeAt(_latchStart == 0 ? now : _latchStart);

                ClearHaltFields();
            }
        }

        public void ClearCounterOverflow()
        {
            var total = ClockTimeInSec();
            if (total < OverflowSeconds)
            {
                return;
            }

            // The base offset may be negative while running; the displayed
            // total remains in the first overflow period after this operation.
            _offsetSec -= total - total % OverflowSeconds;
            if (_halt)
            {
                SynchronizeHaltFields();
            }
        }

        private long ClockTimeInSec()
        {
            var timestamp = _latchStart == 0 ? _clock.CurrentTimeMillis() : _latchStart;
            return ClockTimeAt(timestamp);
        }

        private long ClockTimeAt(long timestampMs)
        {
            if (_halt)
            {
                return _offsetSec;
            }

            return _offsetSec + (timestampMs - _clockStart) / 1000;
        }

        public bool TryDeserialize(long[] clockData)
        {
            if (clockData == null)
            {
                return false;
            }

            if (clockData.Length == ExtendedClockDataLength &&
                clockData[12] == ExtendedClockDataVersion)
            {
                return TryDeserializeExtended(clockData);
            }

            if (clockData.Length == LegacyClockDataLength ||
                clockData.Length == MillisClockDataLength ||
                clockData.Length == ExtendedClockDataLength && clockData[12] == 0 &&
                HasZeroExtendedTail(clockData))
            {
                return TryDeserializeLegacy(clockData);
            }

            return false;
        }

        public void Deserialize(long[] clockData)
        {
            TryDeserialize(clockData);
        }

        private static bool HasZeroExtendedTail(long[] data)
        {
            for (var i = 12; i < data.Length; i++)
            {
                if (data[i] != 0)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryDeserializeLegacy(long[] clockData)
        {
            if (!IsValid(clockData[0], 59) || !IsValid(clockData[1], 59) ||
                !IsValid(clockData[2], 23) || !IsValid(clockData[3], 255) ||
                !IsValid(clockData[4], 1) ||
                !TryGetTimestamp(clockData, 10, 11, clockData.Length > 11, out var timestampMs) ||
                timestampMs <= 0)
            {
                return false;
            }

            var total = clockData[0] + clockData[1] * 60 + clockData[2] * 3600 +
                        (clockData[3] + clockData[4] * 256) * SecondsPerDay;
            _clockStart = timestampMs;
            _offsetSec = total;
            _halt = false;
            _latchStart = 0;
            _haltStart = 0;
            ClearHaltFields();
            return true;
        }

        private bool TryDeserializeExtended(long[] data)
        {
            if (!TryGetTimestamp(data, 10, 11, true, out var snapshotMs) ||
                !TryGetTimestamp(data, 15, 16, true, out var clockStart) ||
                !TryGetOptionalTimestamp(data, 17, 18, out var latchStart) ||
                !TryGetOptionalTimestamp(data, 19, 20, out var haltStart) ||
                data[13] < 0 || (data[13] & ~AllowedFlags) != 0 ||
                !IsValid(data[21], 59) || !IsValid(data[22], 59) ||
                !IsValid(data[23], 23) || !IsValid(data[24], DaysPerOverflow - 1))
            {
                return false;
            }

            var halt = (data[13] & HaltFlag) != 0;
            var latched = (data[13] & LatchedFlag) != 0;
            if (snapshotMs <= 0 || clockStart <= 0 || clockStart > snapshotMs || latched &&
                (latchStart <= 0 || latchStart > snapshotMs || latchStart < clockStart) ||
                !latched && latchStart != 0 || halt &&
                (haltStart <= 0 || haltStart < clockStart || haltStart > snapshotMs) ||
                !halt && haltStart != 0)
            {
                return false;
            }

            var offset = data[14];
            var visibleTimestamp = latched ? latchStart : halt ? haltStart : snapshotMs;
            long total;
            try
            {
                total = halt ? offset : checked(offset + (visibleTimestamp - clockStart) / 1000);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (total < 0 || halt && offset < 0)
            {
                return false;
            }

            GetRegisterValues(total, out var seconds, out var minutes, out var hours,
                out var dayLow, out var dayHigh);
            if (data[0] != seconds || data[1] != minutes || data[2] != hours ||
                data[3] != dayLow || data[4] != dayHigh ||
                data[5] != data[0] || data[6] != data[1] || data[7] != data[2] ||
                data[8] != data[3] || data[9] != data[4])
            {
                return false;
            }

            var overflow = total >= OverflowSeconds;
            if (((data[13] & OverflowFlag) != 0) != overflow)
            {
                return false;
            }

            if (halt)
            {
                var haltDays = total / SecondsPerDay % DaysPerOverflow;
                if (data[21] != total % 60 || data[22] != total / 60 % 60 ||
                    data[23] != total / 3600 % 24 || data[24] != haltDays)
                {
                    return false;
                }
            }
            else if (data[21] != 0 || data[22] != 0 || data[23] != 0 || data[24] != 0)
            {
                return false;
            }

            _offsetSec = offset;
            _clockStart = clockStart;
            _halt = halt;
            _latchStart = latched ? latchStart : 0;
            _haltStart = haltStart;
            if (halt)
            {
                SynchronizeHaltFields();
            }
            else
            {
                ClearHaltFields();
            }

            return true;
        }

        private static bool TryGetTimestamp(long[] data, int secondsIndex, int millisIndex,
            bool hasMillis, out long timestampMs)
        {
            timestampMs = 0;
            var seconds = data[secondsIndex];
            var millis = hasMillis ? data[millisIndex] : 0;
            if (seconds < 0 || seconds > long.MaxValue / 1000 || millis < 0 || millis > 999)
            {
                return false;
            }

            try
            {
                timestampMs = checked(seconds * 1000 + millis);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private static bool TryGetOptionalTimestamp(long[] data, int secondsIndex, int millisIndex,
            out long timestampMs)
        {
            if (data[secondsIndex] == 0 && data[millisIndex] == 0)
            {
                timestampMs = 0;
                return true;
            }

            return TryGetTimestamp(data, secondsIndex, millisIndex, true, out timestampMs);
        }

        private static bool IsValid(long value, long maximum) => value >= 0 && value <= maximum;

        private static void GetRegisterValues(long total, out long seconds, out long minutes,
            out long hours, out long dayLow, out long dayHigh)
        {
            seconds = total % 60;
            minutes = total / 60 % 60;
            hours = total / 3600 % 24;
            var days = total / SecondsPerDay;
            dayLow = days % 256;
            dayHigh = days / 256 % 2;
        }

        private static void SetRegisterValues(long[] data, long total)
        {
            GetRegisterValues(total, out var seconds, out var minutes, out var hours,
                out var dayLow, out var dayHigh);
            data[0] = data[5] = seconds;
            data[1] = data[6] = minutes;
            data[2] = data[7] = hours;
            data[3] = data[8] = dayLow;
            data[4] = data[9] = dayHigh;
        }

        private static long GetTimestamp(long[] data, int secondsIndex, int millisIndex) =>
            checked(data[secondsIndex] * 1000 + data[millisIndex]);

        private static void SetTimestamp(long[] data, int secondsIndex, int millisIndex, long value)
        {
            data[secondsIndex] = value / 1000;
            data[millisIndex] = value % 1000;
        }

        public long[] Serialize() => CreateSnapshot(_clock.CurrentTimeMillis());

        private long[] CreateSnapshot(long now)
        {
            var visibleTimestamp = _latchStart != 0 ? _latchStart : now;
            var total = ClockTimeAt(visibleTimestamp);
            var data = new long[ExtendedClockDataLength];
            SetRegisterValues(data, total);
            SetTimestamp(data, 10, 11, now);
            data[12] = ExtendedClockDataVersion;
            data[13] = (_halt ? HaltFlag : 0) | (_latchStart != 0 ? LatchedFlag : 0) |
                       (total >= OverflowSeconds ? OverflowFlag : 0);
            data[14] = _offsetSec;
            SetTimestamp(data, 15, 16, _clockStart);
            SetTimestamp(data, 17, 18, _latchStart);
            SetTimestamp(data, 19, 20, _haltStart);
            data[21] = _haltSeconds;
            data[22] = _haltMinutes;
            data[23] = _haltHours;
            data[24] = _haltDays;
            return data;
        }

        private void SynchronizeHaltFields()
        {
            if (!_halt)
            {
                ClearHaltFields();
                return;
            }

            _haltSeconds = (int)(_offsetSec % 60);
            _haltMinutes = (int)(_offsetSec / 60 % 60);
            _haltHours = (int)(_offsetSec / 3600 % 24);
            _haltDays = (int)(_offsetSec / SecondsPerDay % DaysPerOverflow);
        }

        private void ClearHaltFields()
        {
            _haltSeconds = 0;
            _haltMinutes = 0;
            _haltHours = 0;
            _haltDays = 0;
        }

        internal void SaveState(state.StateWriter writer)
        {
            // State timestamps are milliseconds relative to the save time.
            // This makes a restore independent of the host's later wall time.
            var now = _clock.CurrentTimeMillis();
            var snapshot = CreateSnapshot(now);
            var data = new long[ExtendedClockDataLength];
            Array.Copy(snapshot, data, data.Length);
            data[10] = checked(GetTimestamp(snapshot, 10, 11) - now);
            data[11] = 0;
            data[12] = StateDataVersion;
            data[15] = checked(GetTimestamp(snapshot, 15, 16) - now);
            data[16] = 0;
            data[17] = _latchStart == 0 ? 0 : checked(_latchStart - now);
            data[18] = 0;
            data[19] = _haltStart == 0 ? 0 : checked(_haltStart - now);
            data[20] = 0;
            foreach (var value in data)
            {
                writer.WriteInt64(value);
            }
        }

        internal void LoadState(state.StateReader reader)
        {
            if (reader.Remaining == LegacyStateLength)
            {
                LoadLegacyState(reader);
                return;
            }

            if (reader.Remaining != ExtendedClockDataLength * 8)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var data = new long[ExtendedClockDataLength];
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = reader.ReadInt64();
            }

            reader.EnsureEnd();
            if (data[12] == ExtendedClockDataVersion)
            {
                // Also accept the absolute representation used by early
                // development snapshots.
                if (!TryDeserialize(data))
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                return;
            }

            if (data[12] != StateDataVersion)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var now = _clock.CurrentTimeMillis();
            long snapshotMs = 0;
            long clockStart = 0;
            long latchStart = 0;
            long haltStart = 0;
            if (data[11] != 0 || data[16] != 0 || data[18] != 0 || data[20] != 0 ||
                !TryRelative(now, data[10], out snapshotMs) ||
                !TryRelative(now, data[15], out clockStart))
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var latched = (data[13] & LatchedFlag) != 0;
            var halt = (data[13] & HaltFlag) != 0;
            if (latched && !TryRelative(now, data[17], out latchStart) ||
                !latched && data[17] != 0 || halt && !TryRelative(now, data[19], out haltStart) ||
                !halt && data[19] != 0)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var absolute = new long[ExtendedClockDataLength];
            Array.Copy(data, absolute, data.Length);
            absolute[12] = ExtendedClockDataVersion;
            SetTimestamp(absolute, 10, 11, snapshotMs);
            SetTimestamp(absolute, 15, 16, clockStart);
            SetTimestamp(absolute, 17, 18, latchStart);
            SetTimestamp(absolute, 19, 20, haltStart);
            if (!TryDeserialize(absolute))
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }
        }

        private void LoadLegacyState(state.StateReader reader)
        {
            var savedOffset = reader.ReadInt64();
            var clockStartOffset = reader.ReadInt64();
            var halt = reader.ReadBool();
            var latched = reader.ReadBool();
            var latchOffset = reader.ReadInt64();
            var haltSeconds = reader.ReadInt32();
            var haltMinutes = reader.ReadInt32();
            var haltHours = reader.ReadInt32();
            var haltDays = reader.ReadInt32();
            reader.EnsureEnd();

            var now = _clock.CurrentTimeMillis();
            long latchStart = 0;
            if (!TryRelative(now, clockStartOffset, out var clockStart) ||
                !IsValid(haltSeconds, 59) || !IsValid(haltMinutes, 59) ||
                !IsValid(haltHours, 23) || !IsValid(haltDays, DaysPerOverflow - 1) ||
                latched && (!TryRelative(now, latchOffset, out latchStart) ||
                            latchStart <= 0 || latchStart < clockStart) ||
                !latched && latchOffset != 0 || halt && savedOffset < 0 ||
                !halt && (haltSeconds != 0 || haltMinutes != 0 || haltHours != 0 || haltDays != 0))
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var offset = savedOffset;
            long haltStart = 0;
            if (halt)
            {
                haltStart = clockStart;
                if (haltStart <= 0 || haltSeconds != offset % 60 ||
                    haltMinutes != offset / 60 % 60 || haltHours != offset / 3600 % 24 ||
                    haltDays != offset / SecondsPerDay % DaysPerOverflow)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }
            }
            else
            {
                var timestamp = latched ? latchStart : now;
                long total;
                try
                {
                    total = checked(offset + (timestamp - clockStart) / 1000);
                }
                catch (OverflowException)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                if (total < 0)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }
            }

            _offsetSec = offset;
            _clockStart = clockStart;
            _halt = halt;
            _latchStart = latchStart;
            _haltStart = haltStart;
            if (halt)
            {
                SynchronizeHaltFields();
            }
            else
            {
                ClearHaltFields();
            }
        }

        private static bool TryRelative(long now, long offset, out long value)
        {
            value = 0;
            if (offset > 0)
            {
                return false;
            }

            try
            {
                value = checked(now + offset);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }
    }
}