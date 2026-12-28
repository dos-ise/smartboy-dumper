using System;
using CoreBoy.gpu;

namespace CoreBoy.memory
{
    public class Hdma : IAddressSpace
    {
        private const int Hdma1 = 0xff51;
        private const int Hdma2 = 0xff52;
        private const int Hdma3 = 0xff53;
        private const int Hdma4 = 0xff54;
        private const int Hdma5 = 0xff55;

        private readonly IAddressSpace _addressSpace;
        private readonly Ram _hdma1234 = new Ram(Hdma1, 4);
        private Gpu.Mode? _gpuMode;

        private bool _transferInProgress;
        private bool _hblankTransfer;
        private bool _lcdEnabled;

        private int _length;
        private int _src;
        private int _dst;
        private int _tick;

        public Hdma(IAddressSpace addressSpace) => _addressSpace = addressSpace;

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteIntArray(_hdma1234.RawSpace);
            writer.WriteByte(_gpuMode.HasValue ? (int)_gpuMode.Value : 0xff);
            writer.WriteBool(_transferInProgress);
            writer.WriteBool(_hblankTransfer);
            writer.WriteBool(_lcdEnabled);
            writer.WriteByte(_length);
            writer.WriteUInt16(_src);
            writer.WriteUInt16(_dst);
            writer.WriteInt32(_tick);
        }

        internal void LoadState(state.StateReader reader)
        {
            reader.ReadIntArrayInto(_hdma1234.RawSpace, 0, 4);
            var mode = reader.ReadByte();
            _gpuMode = mode == 0xff ? null : (Gpu.Mode)mode;
            _transferInProgress = reader.ReadBool();
            _hblankTransfer = reader.ReadBool();
            _lcdEnabled = reader.ReadBool();
            _length = reader.ReadByte();
            _src = reader.ReadUInt16();
            _dst = reader.ReadUInt16();
            _tick = reader.ReadInt32();
        }

        public bool Accepts(int address) => address >= Hdma1 && address <= Hdma5;

        public void Tick()
        {
            if (!IsTransferInProgress())
            {
                return;
            }

            if (++_tick < 0x20)
            {
                return;
            }

            for (var j = 0; j < 0x10; j++)
            {
                _addressSpace.SetByte(_dst + j, _addressSpace.GetByte(_src + j));
            }

            _src += 0x10;
            _dst += 0x10;
            if (_length-- == 0)
            {
                _transferInProgress = false;
                _length = 0x7f;
            }
            else if (_hblankTransfer)
            {
                _gpuMode = null; // wait until next HBlank
            }
        }

        public void SetByte(int address, int value)
        {
            if (_hdma1234.Accepts(address))
            {
                _hdma1234.SetByte(address, value);
            }
            else if (address == Hdma5)
            {
                //if (_transferInProgress && (address & (1 << 7)) == 0) // Apparently the second part of this expression is always true
                if (_transferInProgress)
                {
                    StopTransfer();
                }
                else
                {
                    StartTransfer(value);
                }
            }
        }

        public int GetByte(int address)
        {
            if (_hdma1234.Accepts(address))
            {
                return 0xff;
            }

            if (address == Hdma5)
            {
                return (_transferInProgress ? 0 : (1 << 7)) | _length;
            }

            throw new ArgumentException();
        }

        public void OnGpuUpdate(Gpu.Mode newGpuMode) => _gpuMode = newGpuMode;
        public void OnLcdSwitch(bool lcdEnabled) => _lcdEnabled = lcdEnabled;

        public bool IsTransferInProgress()
        {
            if (!_transferInProgress)
            {
                return false;
            }

            if (_hblankTransfer && (_gpuMode == Gpu.Mode.HBlank || !_lcdEnabled))
            {
                return true;
            }

            return !_hblankTransfer;
        }

        private void StartTransfer(int reg)
        {
            _hblankTransfer = (reg & (1 << 7)) != 0;
            _length = reg & 0x7f;

            _src = (_hdma1234.GetByte(Hdma1) << 8) | (_hdma1234.GetByte(Hdma2) & 0xf0);
            _dst = ((_hdma1234.GetByte(Hdma3) & 0x1f) << 8) | (_hdma1234.GetByte(Hdma4) & 0xf0);
            _src = _src & 0xfff0;
            _dst = (_dst & 0x1fff) | 0x8000;

            _transferInProgress = true;
        }

        private void StopTransfer() => _transferInProgress = false;
    }
}