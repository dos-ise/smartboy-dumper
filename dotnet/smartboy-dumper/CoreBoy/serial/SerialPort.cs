using System;
using System.Diagnostics;
using System.IO;
using CoreBoy.cpu;

namespace CoreBoy.serial
{
    public class SerialPort : IAddressSpace
    {
        private readonly SerialEndpoint _serialEndpoint;
        private readonly InterruptManager _interruptManager;
        private readonly SpeedMode _speedMode;
        private int _sb;
        private int _sc;
        private bool _transferInProgress;
        private int _divider;
        private int _transferTicks = Gameboy.TicksPerSec / 8192;

        public SerialPort(InterruptManager interruptManager, SerialEndpoint serialEndpoint, SpeedMode speedMode)
        {
            _interruptManager = interruptManager;
            _serialEndpoint = serialEndpoint;
            _speedMode = speedMode;
            UpdateTransferTicks();
            speedMode.SpeedChanged += UpdateTransferTicks;
        }

        private void UpdateTransferTicks()
        {
            _transferTicks = Gameboy.TicksPerSec / 8192 / _speedMode.GetSpeedMode();
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteByte(_sb);
            writer.WriteByte(_sc);
            writer.WriteBool(_transferInProgress);
            writer.WriteInt32(_divider);
        }

        internal void LoadState(state.StateReader reader)
        {
            _sb = reader.ReadByte();
            _sc = reader.ReadByte();
            _transferInProgress = reader.ReadBool();
            _divider = reader.ReadInt32();
            UpdateTransferTicks();
        }

        public void Tick()
        {
            if (!_transferInProgress)
            {
                return;
            }

            if (++_divider >= _transferTicks)
            {
                _transferInProgress = false;
                _sc &= ~0x80;
                try
                {
                    _sb = _serialEndpoint.transfer(_sb);
                }
                catch (IOException e)
                {
                    Debug.WriteLine($"Can't transfer byte {e}");
                    _sb = 0;
                }

                _sc &= 0x7f;
                _interruptManager.RequestInterrupt(InterruptManager.InterruptType.Serial);
            }
        }

        public bool Accepts(int address)
        {
            return address == 0xff01 || address == 0xff02;
        }

        public void SetByte(int address, int value)
        {
            if (address == 0xff01)
            {
                _sb = value;
            }
            else if (address == 0xff02)
            {
                _sc = value;
                // Bit 0 = clock select: 1 = internal clock, 0 = external (link cable).
                // Without a link partner an external-clock transfer never completes.
                if ((_sc & 0x81) == 0x81)
                {
                    StartTransfer();
                }
                else
                {
                    _transferInProgress = false;
                }
            }
        }

        public int GetByte(int address)
        {
            if (address == 0xff01)
            {
                return _sb;
            }
            else if (address == 0xff02)
            {
                return _sc | 0b01111110;
            }
            else
            {
                throw new ArgumentException();
            }
        }

        private void StartTransfer()
        {
            _transferInProgress = true;
            _divider = 0;
        }
    }
}
