using CoreBoy.cpu;

namespace CoreBoy.memory
{
    public class Dma : IAddressSpace
    {
        private readonly IAddressSpace _addressSpace;
        private readonly IAddressSpace _oam;
        private readonly SpeedMode _speedMode;

        private bool _transferInProgress;
        private bool _restarted;
        private int _from;
        private int _ticks;
        private int _regValue = 0xff;
        private int _transferTicks = 648;

        public Dma(IAddressSpace addressSpace, IAddressSpace oam, SpeedMode speedMode)
        {
            _addressSpace = new DmaAddressSpace(addressSpace);
            _speedMode = speedMode;
            _oam = oam;
            _transferTicks = 648 / speedMode.GetSpeedMode();
            speedMode.SpeedChanged += UpdateTransferTicks;
        }

        private void UpdateTransferTicks()
        {
            _transferTicks = 648 / _speedMode.GetSpeedMode();
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteBool(_transferInProgress);
            writer.WriteBool(_restarted);
            writer.WriteUInt16(_from);
            writer.WriteInt32(_ticks);
            writer.WriteByte(_regValue);
        }

        internal void LoadState(state.StateReader reader)
        {
            _transferInProgress = reader.ReadBool();
            _restarted = reader.ReadBool();
            _from = reader.ReadUInt16();
            _ticks = reader.ReadInt32();
            _regValue = reader.ReadByte();
            UpdateTransferTicks();
        }

        public bool Accepts(int address)
        {
            return address == 0xff46;
        }

        public void Tick()
        {
            if (!_transferInProgress) return;
            if (++_ticks < _transferTicks) return;

            _transferInProgress = false;
            _restarted = false;
            _ticks = 0;

            for (var i = 0; i < 0xa0; i++)
            {
                _oam.SetByte(0xfe00 + i, _addressSpace.GetByte(_from + i));
            }
        }

        public void SetByte(int address, int value)
        {
            _from = value * 0x100;
            _restarted = IsOamBlocked();
            _ticks = 0;
            _transferInProgress = true;
            _regValue = value;
        }

        public int GetByte(int address) => _regValue;
        public bool IsOamBlocked() => _restarted || _transferInProgress && _ticks >= 5;
    }
}
