using System;

namespace CoreBoy.sound
{

    public sealed class SoundMode1 : SoundModeBase
    {
        private int _freqDivider;
        private int _lastOutput;
        private int _i;
        private readonly FrequencySweep _frequencySweep;
        private readonly VolumeEnvelope _volumeEnvelope;

        public SoundMode1(bool gbc) : base(0xff10, 64, gbc)
        {
            _frequencySweep = new FrequencySweep();
            _volumeEnvelope = new VolumeEnvelope();
        }

        internal override void SaveState(state.StateWriter writer)
        {
            base.SaveState(writer);
            writer.WriteInt32(_freqDivider);
            writer.WriteInt32(_lastOutput);
            writer.WriteInt32(_i);
            _frequencySweep.SaveState(writer);
            _volumeEnvelope.SaveState(writer);
        }

        internal override void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal override void LoadState(state.StateReader reader, bool ensureEnd)
        {
            base.LoadState(reader, false);
            _freqDivider = reader.ReadInt32();
            _lastOutput = reader.ReadRange(1);
            _i = reader.ReadRange(7);
            _frequencySweep.LoadState(reader, false);
            _volumeEnvelope.LoadState(reader, false);
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public override void Start()
        {
            LazyTicks = 0;
            _i = 0;
            if (Gbc)
            {
                Length.Reset();
            }

            Length.Start();
            _frequencySweep.Start();
            _volumeEnvelope.Start();
        }

        public override bool IsActive => base.IsActive || Length.IsActive || _volumeEnvelope.IsRunning ||
                                         _frequencySweep.IsActive;

        internal override void Sync()
        {
            if (LazyTicks == 0)
            {
                return;
            }

            var ticks = LazyTicks;
            LazyTicks = 0;
            _volumeEnvelope.Tick(ticks);
            Length.Tick(ticks);
            if (Length.Enabled && ChannelEnabled && Length.Length == 0)
            {
                ChannelEnabled = false;
            }

            _frequencySweep.Tick(ticks);
            if (ChannelEnabled && !_frequencySweep.IsEnabled())
            {
                ChannelEnabled = false;
            }
        }

        protected override void Trigger()
        {
            _i = 0;
            _freqDivider = 1;
            _volumeEnvelope.Trigger();
        }

        public override int Tick()
        {
            _volumeEnvelope.Tick();
            UpdateLength();
            UpdateSweep();
            if (!DacEnabled || !ChannelEnabled)
            {
                return 0;
            }

            if (--_freqDivider == 0)
            {
                ResetFreqDivider();
                _lastOutput = ((GetDuty() & (1 << _i)) >> _i);
                _i = (_i + 1) & 7;
            }

            return _lastOutput * _volumeEnvelope.CurrentVolume;
        }

        protected override void SetNr0(int value)
        {
            base.SetNr0(value);
            _frequencySweep.SetNr10(value);
        }

        protected override void SetNr1(int value)
        {
            base.SetNr1(value);
            Length.SetLength(64 - (value & 0b00111111));
        }

        protected override void SetNr2(int value)
        {
            base.SetNr2(value);
            _volumeEnvelope.SetNr2(value);
            DacEnabled = (value & 0b11111000) != 0;
            ChannelEnabled &= DacEnabled;
        }

        protected override void SetNr3(int value)
        {
            base.SetNr3(value);
            _frequencySweep.SetNr13(value);
        }

        protected override void SetNr4(int value)
        {
            base.SetNr4(value);
            _frequencySweep.SetNr14(value);
        }

        protected override int GetNr3()
        {
            return _frequencySweep.GetNr13();
        }

        protected override int GetNr4()
        {
            return (Nr4 & 0b11111000) | (_frequencySweep.GetNr14() & 0b00000111);
        }

        private int GetDuty()
        {
            switch (Nr1 >> 6)
            {
                case 0:
                    return 0b00000001;
                case 1:
                    return 0b10000001;
                case 2:
                    return 0b10000111;
                case 3:
                    return 0b01111110;
                default:
                    throw new InvalidOperationException("Illegal state exception");
            }
        }

        private void ResetFreqDivider()
        {
            _freqDivider = GetFrequency() * 4;
        }

        private void UpdateSweep()
        {
            _frequencySweep.Tick();
            if (ChannelEnabled && !_frequencySweep.IsEnabled())
            {
                ChannelEnabled = false;
            }
        }
    }

}