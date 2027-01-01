using System;
using CoreBoy.memory;

namespace CoreBoy.sound
{
    public sealed class Sound : IAddressSpace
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
        private readonly SoundMode1 _channel1;
        private readonly SoundMode2 _channel2;
        private readonly SoundMode3 _channel3;
        private readonly SoundMode4 _channel4;
        private readonly bool[] _overridenEnabled = {true, true, true, true};
        private readonly int[] _lastChannels = new int[4];
        private long _sampleAccumulator;
        private long _leftSum;
        private long _rightSum;
        private int _sampleCount;
        private int _mixedLeft;
        private int _mixedRight;
        private bool _mixerDirty = true;
        private bool _enabled;
        private bool _outputStarted;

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
                EmitSample(0, 0);
                return;
            }

            var channel1 = _channel1.IsActive ? _channel1.Tick() : _channel1.SkipTick();
            var channel2 = _channel2.IsActive ? _channel2.Tick() : _channel2.SkipTick();
            var channel3 = _channel3.IsActive ? _channel3.Tick() : _channel3.SkipTick();
            var channel4 = _channel4.IsActive ? _channel4.Tick() : _channel4.SkipTick();

            if (channel1 != _lastChannels[0] || channel2 != _lastChannels[1] ||
                channel3 != _lastChannels[2] || channel4 != _lastChannels[3])
            {
                _lastChannels[0] = channel1;
                _lastChannels[1] = channel2;
                _lastChannels[2] = channel3;
                _lastChannels[3] = channel4;
                _mixerDirty = true;
            }

            if (_mixerDirty)
            {
                MixChannels(channel1, channel2, channel3, channel4, out _mixedLeft, out _mixedRight);
                _mixerDirty = false;
            }

            _leftSum += _mixedLeft;
            _rightSum += _mixedRight;
            _sampleCount++;
            _sampleAccumulator += 44100;
            if (_sampleAccumulator < Gameboy.TicksPerSec)
            {
                return;
            }

            _sampleAccumulator -= Gameboy.TicksPerSec;
            _output.Play((int)(_leftSum / _sampleCount), (int)(_rightSum / _sampleCount));
            _leftSum = 0;
            _rightSum = 0;
            _sampleCount = 0;
        }

        private void MixChannels(int c1, int c2, int c3, int c4, out int mixedLeft, out int mixedRight)
        {
            var selection = _ram.GetByte(0xff25);
            var left = 0;
            var right = 0;
            if (_overridenEnabled[0])
            {
                var analog = _channel1.IsDacEnabled() ? 15 - 2 * c1 : 0;
                if ((selection & 0x10) != 0) left += analog;
                if ((selection & 0x01) != 0) right += analog;
            }

            if (_overridenEnabled[1])
            {
                var analog = _channel2.IsDacEnabled() ? 15 - 2 * c2 : 0;
                if ((selection & 0x20) != 0) left += analog;
                if ((selection & 0x02) != 0) right += analog;
            }

            if (_overridenEnabled[2])
            {
                var analog = _channel3.IsDacEnabled() ? 15 - 2 * c3 : 0;
                if ((selection & 0x40) != 0) left += analog;
                if ((selection & 0x04) != 0) right += analog;
            }

            if (_overridenEnabled[3])
            {
                var analog = _channel4.IsDacEnabled() ? 15 - 2 * c4 : 0;
                if ((selection & 0x80) != 0) left += analog;
                if ((selection & 0x08) != 0) right += analog;
            }

            var volumes = _ram.GetByte(0xff24);
            mixedLeft = left * (((volumes >> 4) & 0b111) + 1);
            mixedRight = right * ((volumes & 0b111) + 1);
        }

        private void EmitSample(int left, int right)
        {
            _leftSum += left;
            _rightSum += right;
            _sampleCount++;
            _sampleAccumulator += 44100;
            if (_sampleAccumulator < Gameboy.TicksPerSec)
            {
                return;
            }

            _sampleAccumulator -= Gameboy.TicksPerSec;
            _output.Play((int)(_leftSum / _sampleCount), (int)(_rightSum / _sampleCount));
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
            if (address == 0xff24 || address == 0xff25)
            {
                _mixerDirty = true;
            }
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
            _lastChannels[0] = _lastChannels[1] = _lastChannels[2] = _lastChannels[3] = 0;
            _mixerDirty = true;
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

            if (!_outputStarted)
            {
                _outputStarted = true;
                _output.Start();
            }
        }

        private void Stop()
        {
            foreach (var s in _allModes)
            {
                s.Stop();
            }
        }

        internal void SaveState(state.StateWriter writer)
        {
            _ram.SaveState(writer);
            writer.WriteInt64(_sampleAccumulator);
            writer.WriteInt64(_leftSum);
            writer.WriteInt64(_rightSum);
            writer.WriteInt32(_sampleCount);
            writer.WriteInt32(_mixedLeft);
            writer.WriteInt32(_mixedRight);
            writer.WriteIntArray(_lastChannels);
            writer.WriteBool(_mixerDirty);
            writer.WriteBool(_enabled);
            foreach (var channel in _allModes)
            {
                channel.SaveState(writer);
            }
        }

        internal void LoadState(state.StateReader reader)
        {
            _ram.LoadState(reader);
            _sampleAccumulator = reader.ReadInt64();
            _leftSum = reader.ReadInt64();
            _rightSum = reader.ReadInt64();
            _sampleCount = reader.ReadRange(int.MaxValue);
            _mixedLeft = reader.ReadInt32();
            _mixedRight = reader.ReadInt32();
            reader.ReadIntArrayInto(_lastChannels, 0, _lastChannels.Length);
            _mixerDirty = reader.ReadBool();
            _enabled = reader.ReadBool();
            foreach (var channel in _allModes)
            {
                channel.LoadState(reader, false);
            }

            reader.EnsureEnd();
            if (_enabled && !_outputStarted)
            {
                _outputStarted = true;
                _output.Start();
            }
        }

        public void EnableChannel(int i, bool enabled) => _overridenEnabled[i] = enabled;
    }
}
