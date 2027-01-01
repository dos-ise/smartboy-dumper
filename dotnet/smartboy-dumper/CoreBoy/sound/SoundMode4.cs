namespace CoreBoy.sound
{
    public sealed class SoundMode4 : SoundModeBase
    {
        private int _lastResult;
        private readonly VolumeEnvelope _volumeEnvelope;
        private readonly PolynomialCounter _polynomialCounter;
        private readonly Lfsr _lfsr = new Lfsr();

        public SoundMode4(bool gbc):base(0xff1f, 64, gbc)
        {
            _volumeEnvelope = new VolumeEnvelope();
            _polynomialCounter = new PolynomialCounter();
        }

        internal override void SaveState(state.StateWriter writer)
        {
            base.SaveState(writer);
            writer.WriteInt32(_lastResult);
            _volumeEnvelope.SaveState(writer);
            _polynomialCounter.SaveState(writer);
            _lfsr.SaveState(writer);
        }

        internal override void LoadState(state.StateReader reader) => LoadState(reader, true);

        internal override void LoadState(state.StateReader reader, bool ensureEnd)
        {
            base.LoadState(reader, false);
            _lastResult = reader.ReadRange(1);
            _volumeEnvelope.LoadState(reader, false);
            _polynomialCounter.LoadState(reader, false);
            _lfsr.LoadState(reader, false);
            if (ensureEnd)
            {
                reader.EnsureEnd();
            }
        }

        public override void Start()
        {
            LazyTicks = 0;
            if (Gbc)
            {
                Length.Reset();
            }

            Length.Start();
            _lfsr.Start();
            _volumeEnvelope.Start();
        }

        public override bool IsActive => base.IsActive || Length.IsActive || _volumeEnvelope.IsRunning;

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
        }


        protected override void Trigger()
        {
            _lfsr.Reset();
            _volumeEnvelope.Trigger();
        }

        public override int Tick()
        {
            _volumeEnvelope.Tick();
            UpdateLength();
            if (!ChannelEnabled || !DacEnabled)
            {
                return 0;
            }

            if (_polynomialCounter.Tick())
            {
                _lastResult = _lfsr.NextBit((Nr3 & (1 << 3)) != 0);
            }

            return _lastResult * _volumeEnvelope.CurrentVolume;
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
            _polynomialCounter.SetNr43(value);
        }
    }
}