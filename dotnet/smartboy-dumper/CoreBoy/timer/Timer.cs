using System;
using CoreBoy.cpu;

namespace CoreBoy.timer
{
    public class Timer : IAddressSpace
    {
        private readonly SpeedMode _speedMode;
        private readonly InterruptManager _interruptManager;
        private static readonly int[] FreqToBit = {9, 3, 5, 7};

        private int _div;
        private int _tac;
        private int _tma;
        private int _tima;
        private bool _previousBit;
        private bool _overflow;
        private int _ticksSinceOverflow;
        private int _timaBit;
        private int _timaMask;
        private bool _timaEnabled;

        public Timer(InterruptManager interruptManager, SpeedMode speedMode)
        {
            _speedMode = speedMode;
            _interruptManager = interruptManager;
            UpdateTimaConfig();
            speedMode.SpeedChanged += UpdateTimaConfig;
        }

        public void Tick()
        {
            var div = (_div + 1) & 0xffff;
            _div = div;
            var bit = _timaEnabled && (div & _timaMask) != 0;
            if (!bit && _previousBit)
            {
                IncTima();
            }

            _previousBit = bit;

            if (!_overflow)
            {
                return;
            }

            _ticksSinceOverflow++;
            if (_ticksSinceOverflow == 4)
            {
                _interruptManager.RequestInterrupt(InterruptManager.InterruptType.Timer);
            }

            if (_ticksSinceOverflow == 5)
            {
                _tima = _tma;
            }

            if (_ticksSinceOverflow == 6)
            {
                _tima = _tma;
                _overflow = false;
                _ticksSinceOverflow = 0;
            }
        }

        private void UpdateTimaConfig()
        {
            var bitPos = FreqToBit[_tac & 0b11];
            bitPos <<= _speedMode.GetSpeedMode() - 1;
            _timaBit = bitPos;
            _timaMask = 1 << bitPos;
            _timaEnabled = (_tac & (1 << 2)) != 0;
        }

        private void IncTima()
        {
            _tima++;
            _tima %= 0x100;
            if (_tima == 0)
            {
                _overflow = true;
                _ticksSinceOverflow = 0;
            }
        }

        private void UpdateDiv(int newDiv)
        {
            _div = newDiv;
            bool bit = (newDiv & _timaMask) != 0 && _timaEnabled;
            if (!bit && _previousBit)
            {
                IncTima();
            }

            _previousBit = bit;
        }

        public bool Accepts(int address) => address >= 0xff04 && address <= 0xff07;

        public void SetByte(int address, int value)
        {
            switch (address)
            {
                case 0xff04:
                    UpdateDiv(0);
                    break;

                case 0xff05:
                    if (_ticksSinceOverflow < 5)
                    {
                        _tima = value;
                        _overflow = false;
                        _ticksSinceOverflow = 0;
                    }

                    break;

                case 0xff06:
                    _tma = value;
                    break;

                case 0xff07:
                    _tac = value;
                    UpdateTimaConfig();
                    break;
            }
        }

        public int GetByte(int address)
        {
            return address switch
            {
                0xff04 => _div >> 8,
                0xff05 => _tima,
                0xff06 => _tma,
                0xff07 => _tac | 0b11111000,
                _ => throw new ArgumentException()
            };
        }
    }
}


