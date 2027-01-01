namespace CoreBoy.gpu.phase
{
    public sealed class VBlankPhase : IGpuPhase
    {
        private int _ticks;

        internal void SaveState(state.StateWriter writer) => writer.WriteInt32(_ticks);

        internal void LoadState(state.StateReader reader)
        {
            _ticks = reader.ReadRange(456);
        }

        public VBlankPhase Start()
        {
            _ticks = 0;
            return this;
        }

        public bool Tick()
        {
            return ++_ticks < 456;
        }

        public bool TickTo(int ticksInLine, int limit)
        {
            if (ticksInLine >= limit)
            {
                _ticks = ticksInLine;
                return false;
            }

            _ticks = ticksInLine;
            return true;
        }
    }
}