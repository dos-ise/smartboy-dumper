namespace CoreBoy.sound
{
    public class Lfsr
    {
        public int Value { get; private set; }

        public Lfsr() => Reset();
        public void Start() => Reset();
        public void Reset() => Value = 0x7fff;

        internal void SaveState(state.StateWriter writer) => writer.WriteInt32(Value);

        internal void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal void LoadState(state.StateReader reader, bool ensureEnd)
        {
            Value = reader.ReadRange(0x7fff);
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public int NextBit(bool widthMode7)
        {
            var x = ((Value & 1) ^ ((Value & 2) >> 1)) != 0;
            Value = Value >> 1;
            Value = Value | (x ? (1 << 14) : 0);
            
            if (widthMode7)
            {
                Value = Value | (x ? (1 << 6) : 0);
            }

            return 1 & ~Value;
        }
    }
}