namespace CoreBoy.sound
{
	public sealed class VolumeEnvelope
    {
        private int _initialVolume;
        private int _envelopeDirection;
        private int _sweep;
        private int _volume;
        private bool _finished;
        private int _i;
        private int _periodTicks;

        public void SetNr2(int register)
        {
            _initialVolume = register >> 4;
            _envelopeDirection = (register & (1 << 3)) == 0 ? -1 : 1;
            _sweep = register & 0b111;
            _periodTicks = _sweep * Gameboy.TicksPerSec / 64;
        }

        public bool IsEnabled() => _sweep > 0;

        public bool IsRunning => !_finished;

        public void Start()
        {
            _finished = true;
            _i = 8192;
        }

        public void Trigger()
        {
            _i = 0;
            _volume = _initialVolume;
            _finished = false;
        }

        public void Tick()
        {
            if (_finished)
            {
                return;
            }

            if ((_volume == 0 && _envelopeDirection == -1) || (_volume == 15 && _envelopeDirection == 1))
            {
                _finished = true;
                return;
            }

            if (++_i == _periodTicks)
            {
                _i = 0;
                _volume += _envelopeDirection;
            }
        }

        public void Tick(long ticks)
        {
            if (_finished)
            {
                return;
            }

            if (_periodTicks == 0)
            {
                if ((_volume == 0 && _envelopeDirection == -1) || (_volume == 15 && _envelopeDirection == 1))
                {
                    _finished = true;
                    return;
                }

                _i = unchecked((int)(_i + ticks));
                return;
            }

            var remaining = ticks;
            while (remaining > 0)
            {
                if ((_volume == 0 && _envelopeDirection == -1) || (_volume == 15 && _envelopeDirection == 1))
                {
                    _finished = true;
                    return;
                }

                if (_i >= _periodTicks)
                {
                    _i = unchecked((int)(_i + remaining));
                    return;
                }

                var toNext = _periodTicks - _i;
                if (remaining < toNext)
                {
                    _i = unchecked((int)(_i + remaining));
                    return;
                }

                remaining -= toNext;
                _i = 0;
                _volume += _envelopeDirection;
            }
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_initialVolume);
            writer.WriteInt32(_envelopeDirection);
            writer.WriteInt32(_sweep);
            writer.WriteInt32(_volume);
            writer.WriteBool(_finished);
            writer.WriteInt32(_i);
        }

        internal void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal void LoadState(state.StateReader reader, bool ensureEnd)
        {
            _initialVolume = reader.ReadRange(15);
            var envelopeDirection = reader.ReadInt32();
            if (envelopeDirection < -1 || envelopeDirection > 1)
            {
                throw new System.IO.InvalidDataException("The save state file is damaged.");
            }

            _envelopeDirection = envelopeDirection;
            _sweep = reader.ReadRange(7);
            _periodTicks = _sweep * Gameboy.TicksPerSec / 64;
            _volume = reader.ReadRange(15);
            _finished = reader.ReadBool();
            _i = reader.ReadInt32();
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public int CurrentVolume => _sweep > 0 ? _volume : _initialVolume;

        public int GetVolume() => IsEnabled() ? _volume : _initialVolume;
    }

}