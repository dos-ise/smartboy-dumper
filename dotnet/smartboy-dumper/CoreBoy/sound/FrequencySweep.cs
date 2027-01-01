namespace CoreBoy.sound
{
    public sealed class FrequencySweep
    {
        private static readonly int Divider = Gameboy.TicksPerSec / 128;

        // sweep parameters
        private int _period;
        private bool _negate;
        private int _shift;

        // current process variables
        private int _timer;
        private int _shadowFreq;
        private int _nr13;
        private int _nr14;
        private int _i;
        private bool _overflow;
        private bool _counterEnabled;
        private bool _negging;

        public void Start()
        {
            _counterEnabled = false;
            _i = 8192;
        }

        public void Trigger()
        {
            _negging = false;
            _overflow = false;

            _shadowFreq = _nr13 | ((_nr14 & 0b111) << 8);
            _timer = _period == 0 ? 8 : _period;
            _counterEnabled = _period != 0 || _shift != 0;

            if (_shift > 0)
            {
                Calculate();
            }
        }

        public void SetNr10(int value)
        {
            _period = (value >> 4) & 0b111;
            _negate = (value & (1 << 3)) != 0;
            _shift = value & 0b111;
            if (_negging && !_negate)
            {
                _overflow = true;
            }
        }

        public void SetNr13(int value) => _nr13 = value;

        public void SetNr14(int value)
        {
            _nr14 = value;
            if ((value & (1 << 7)) != 0)
            {
                Trigger();
            }
        }

        public int GetNr13() => _nr13;
        public int GetNr14() => _nr14;

        public void Tick()
        {
            if (++_i != Divider) return;

            _i = 0;

            if (!_counterEnabled) return;
            
            _timer--;

            if (_timer != 0) return;

            _timer = _period == 0 ? 8 : _period;

            if (_period == 0) return;

            var newFreq = Calculate();

            if (_overflow || _shift == 0) return;

            _shadowFreq = newFreq;
            _nr13 = _shadowFreq & 0xff;
            _nr14 = (_shadowFreq & 0x700) >> 8;

            Calculate();
        }

        public bool IsActive => _counterEnabled;

        public void Tick(long ticks)
        {
            var total = _i + ticks;
            var wraps = total / Divider;
            _i = (int)(total % Divider);
            if (!_counterEnabled)
            {
                return;
            }

            for (var w = 0L; w < wraps; w++)
            {
                _timer--;

                if (_timer != 0) continue;

                _timer = _period == 0 ? 8 : _period;

                if (_period == 0) continue;

                var newFreq = Calculate();

                if (_overflow || _shift == 0) continue;

                _shadowFreq = newFreq;
                _nr13 = _shadowFreq & 0xff;
                _nr14 = (_shadowFreq & 0x700) >> 8;

                Calculate();
            }
        }

        private int Calculate()
        {
            var freq = _shadowFreq >> _shift;
            if (_negate)
            {
                freq = _shadowFreq - freq;
                _negging = true;
            }
            else
            {
                freq = _shadowFreq + freq;
            }

            if (freq > 2047)
            {
                _overflow = true;
            }

            return freq;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_period);
            writer.WriteBool(_negate);
            writer.WriteInt32(_shift);
            writer.WriteInt32(_timer);
            writer.WriteInt32(_shadowFreq);
            writer.WriteByte(_nr13);
            writer.WriteByte(_nr14);
            writer.WriteInt32(_i);
            writer.WriteBool(_overflow);
            writer.WriteBool(_counterEnabled);
            writer.WriteBool(_negging);
        }

        internal void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal void LoadState(state.StateReader reader, bool ensureEnd)
        {
            _period = reader.ReadRange(7);
            _negate = reader.ReadBool();
            _shift = reader.ReadRange(7);
            _timer = reader.ReadInt32();
            _shadowFreq = reader.ReadRange(2047);
            _nr13 = reader.ReadByte();
            _nr14 = reader.ReadByte();
            _i = reader.ReadRange(Divider - 1);
            _overflow = reader.ReadBool();
            _counterEnabled = reader.ReadBool();
            _negging = reader.ReadBool();
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public bool IsEnabled() => !_overflow;
    }
}