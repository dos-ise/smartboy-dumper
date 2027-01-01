namespace CoreBoy.sound
{
    public sealed class LengthCounter
    {
        private int _i;
        private const int Divider = 4_194_304 / 256;
        private readonly int _fullLength;

        public bool Enabled { get; private set; }
        public int Length { get; private set; }
        public bool IsActive => Enabled && Length > 0;

        public LengthCounter(int fullLength)
        {
            _fullLength = fullLength;
        }

        public void Start()
        {
            _i = 8192;
        }

        public void Tick()
        {
            if (++_i == Divider)
            {
                _i = 0;
                if (Enabled && Length > 0)
                {
                    Length--;
                }
            }
        }

        public void Tick(long ticks)
        {
            var total = _i + ticks;
            var wraps = total / Divider;
            _i = (int)(total % Divider);
            if (wraps > 0 && Enabled && Length > 0)
            {
                Length = wraps >= Length ? 0 : Length - (int)wraps;
            }
        }

        public void SetLength(int len)
        {
            Length = len == 0 ? _fullLength : len;
        }

        public void SetNr4(int value)
        {
            var enable = (value & (1 << 6)) != 0;
            var trigger = (value & (1 << 7)) != 0;

            if (Enabled)
            {
                if (Length == 0 && trigger)
                {
                    if (enable && _i < Divider / 2)
                    {
                        SetLength(_fullLength - 1);
                    }
                    else
                    {
                        SetLength(_fullLength);
                    }
                }
            }
            else if (enable)
            {
                if (Length > 0 && _i < Divider / 2)
                {
                    Length--;
                }

                if (Length == 0 && trigger && _i < Divider / 2)
                {
                    SetLength(_fullLength - 1);
                }
            }
            else
            {
                if (Length == 0 && trigger)
                {
                    SetLength(_fullLength);
                }
            }

            Enabled = enable;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt64(_i);
            writer.WriteBool(Enabled);
            writer.WriteInt32(Length);

        }

        internal void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal void LoadState(state.StateReader reader, bool ensureEnd)
        {
            var i = reader.ReadInt64();
            if (i < 0 || i >= Divider)
            {
                throw new System.IO.InvalidDataException("The save state file is damaged.");
            }

            _i = (int)i;
            Enabled = reader.ReadBool();
            Length = reader.ReadRange(_fullLength);
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public override string ToString()
        {
            return $"LengthCounter[l={Length},f={_fullLength},c={_i},{(Enabled ? "enabled" : "disabled")}]";
        }

        public void Reset()
        {
            Enabled = true;
            _i = 0;
            Length = 0;
        }
    }

}