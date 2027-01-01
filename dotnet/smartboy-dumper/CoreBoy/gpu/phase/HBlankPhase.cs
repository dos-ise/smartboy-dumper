namespace CoreBoy.gpu.phase
{
    public sealed class HBlankPhase : IGpuPhase
    {

        private int _ticks;

        internal void SaveState(state.StateWriter writer) => writer.WriteInt32(_ticks);

        internal void LoadState(state.StateReader reader)
        {
            _ticks = reader.ReadRange(456);
        }

        public HBlankPhase Start(int ticksInLine)
        {
            _ticks = ticksInLine;
            return this;
        }

        public bool Tick()
        {
            _ticks++;
            return _ticks < 456;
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