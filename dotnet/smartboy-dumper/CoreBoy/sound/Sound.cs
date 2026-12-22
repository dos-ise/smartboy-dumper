using System;
using CoreBoy.memory;

namespace CoreBoy.sound
{
    public class Sound : IAddressSpace
    {
        private static readonly int[] Masks = {
            0x80, 0x3f, 0x00, 0xff, 0xbf,
            0xff, 0x3f, 0x00, 0xff, 0xbf,
            0x7f, 0xff, 0x9f, 0xff, 0xbf,
            0xff, 0xff, 0x00, 0x00, 0xbf,
            0x00, 0x00, 0x70,
            0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        };

        private readonly SoundModeBase[] _allModes = new SoundModeBase[4];
        private readonly Ram _ram = new Ram(0xff24, 0x03);
        private readonly ISoundOutput _output;
        private readonly SoundModeBase _channel1;
        private readonly SoundModeBase _channel2;
        private readonly SoundModeBase _channel3;
        private readonly SoundModeBase _channel4;
        private readonly bool[] _overridenEnabled = {true, true, true, true};
        private long _sampleAccumulator;
        private long _leftSum;
        private long _rightSum;
        private int _sampleCount;
        private bool _enabled;

        public Sound(ISoundOutput output, bool gbc)
        {
            _channel1 = new SoundMode1(gbc);
            _channel2 = new SoundMode2(gbc);
            _channel3 = new SoundMode3(gbc);
            _channel4 = new SoundMode4(gbc);
            _allModes[0] = _channel1;
            _allModes[1] = _channel2;
            _allModes[2] = _channel3;
            _allModes[3] = _channel4;
            _output = output;
        }

        public void Tick()
        {
            if (!_enabled)
            {
                return;
            }

            var channel1 = _channel1.Tick();
            var channel2 = _channel2.Tick();
            var channel3 = _channel3.Tick();
            var channel4 = _channel4.Tick();

            var selection = _ram.GetByte(0xff25);
            var left = 0;
            var right = 0;
            if (_overridenEnabled[0])
            {
                if ((selection & 0x10) != 0) left += channel1;
                if ((selection & 0x01) != 0) right += channel1;
            }

            if (_overridenEnabled[1])
            {
                if ((selection & 0x20) != 0) left += channel2;
                if ((selection & 0x02) != 0) right += channel2;
            }

            if (_overridenEnabled[2])
            {
                if ((selection & 0x40) != 0) left += channel3;
                if ((selection & 0x04) != 0) right += channel3;
            }

            if (_overridenEnabled[3])
            {
                if ((selection & 0x80) != 0) left += channel4;
                if ((selection & 0x08) != 0) right += channel4;
            }

            left /= 4;
            right /= 4;

            var volumes = _ram.GetByte(0xff24);
            left *= ((volumes >> 4) & 0b111);
            right *= (volumes & 0b111);

            _leftSum += left;
            _rightSum += right;
            _sampleCount++;
            _sampleAccumulator += 44100;
            if (_sampleAccumulator < Gameboy.TicksPerSec)
            {
                return;
            }

            _sampleAccumulator -= Gameboy.TicksPerSec;
            _output.Play(
                (byte)(_leftSum / _sampleCount),
                (byte)(_rightSum / _sampleCount));
            _leftSum = 0;
            _rightSum = 0;
            _sampleCount = 0;
        }

        private IAddressSpace GetAddressSpace(int address)
        {
            foreach (var m in _allModes)
            {
                if (m.Accepts(address))
                {
                    return m;
                }
            }

            if (_ram.Accepts(address))
            {
                return _ram;
            }

            return null;
        }

        public bool Accepts(int address) => GetAddressSpace(address) != null;

        public void SetByte(int address, int value)
        {
            if (address == 0xff26)
            {
                if ((value & (1 << 7)) == 0)
                {
                    if (_enabled)
                    {
                        _enabled = false;
                        Stop();
                    }
                }
                else
                {
                    if (!_enabled)
                    {
                        _enabled = true;
                        Start();
                    }
                }

                return;
            }

            var s = GetAddressSpace(address);
            if (s == null)
            {
                throw new ArgumentException();
            }

            s.SetByte(address, value);
        }


        public int GetByte(int address)
        {
            int result;
            if (address == 0xff26)
            {
                result = 0;
                for (var i = 0; i < _allModes.Length; i++)
                {
                    result |= _allModes[i].IsEnabled() ? (1 << i) : 0;
                }

                result |= _enabled ? (1 << 7) : 0;
            }
            else
            {
                result = GetUnmaskedByte(address);
            }

            return result | Masks[address - 0xff10];
        }

        private int GetUnmaskedByte(int address)
        {
            var s = GetAddressSpace(address);
            if (s == null)
            {
                throw new ArgumentException();
            }

            return s.GetByte(address);
        }

        private void Start()
        {
            _sampleAccumulator = 0;
            _leftSum = 0;
            _rightSum = 0;
            _sampleCount = 0;
            for (var i = 0xff10; i <= 0xff25; i++)
            {
                var v = 0;
                // lengths should be preserved
                if (i == 0xff11 || i == 0xff16 || i == 0xff20)
                {
                    // channel 1, 2, 4 lengths
                    v = GetUnmaskedByte(i) & 0b00111111;
                }
                else if (i == 0xff1b)
                {
                    // channel 3 length
                    v = GetUnmaskedByte(i);
                }

                SetByte(i, v);
            }

            foreach (var m in _allModes)
            {
                m.Start();
            }

            _output.Start();
        }

        private void Stop()
        {
            _output.Stop();
            foreach (var s in _allModes)
            {
                s.Stop();
            }
        }

        public void EnableChannel(int i, bool enabled) => _overridenEnabled[i] = enabled;
    }
}