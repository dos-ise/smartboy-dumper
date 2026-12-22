namespace CoreBoy.cpu
{
    public class SpeedMode : IAddressSpace
    {
        private bool _currentSpeed;
        private bool _prepareSpeedSwitch;
        private int _mode = 1;

        public event System.Action? SpeedChanged;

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
