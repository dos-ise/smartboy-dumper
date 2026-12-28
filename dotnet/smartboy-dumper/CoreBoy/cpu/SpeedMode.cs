namespace CoreBoy.cpu
{
    public class SpeedMode : IAddressSpace
    {
        private bool _currentSpeed;
        private bool _prepareSpeedSwitch;
        private int _mode = 1;

        public event System.Action? SpeedChanged;

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteBool(_currentSpeed);
            writer.WriteBool(_prepareSpeedSwitch);
        }

        internal void LoadState(state.StateReader reader)
        {
            _currentSpeed = reader.ReadBool();
            _prepareSpeedSwitch = reader.ReadBool();
            _mode = _currentSpeed ? 2 : 1;
            SpeedChanged?.Invoke();
        }

        public bool Accepts(int address) => address == 0xff4d;
        public void SetByte(int address, int value) => _prepareSpeedSwitch = (value & 0x01) != 0;
        public int GetByte(int address) => (_currentSpeed ? (1 << 7) : 0) | (_prepareSpeedSwitch ? (1 << 0) : 0) | 0b01111110;

        public bool OnStop()
        {
            if (!_prepareSpeedSwitch) return false;

            _currentSpeed = !_currentSpeed;
            _mode = _currentSpeed ? 2 : 1;
            _prepareSpeedSwitch = false;
            SpeedChanged?.Invoke();
            return true;
        }

        public int GetSpeedMode() => _mode;
    }
}
