using System.Collections.Generic;
using System.IO;

namespace CoreBoy.cpu
{
    public class InterruptManager : IAddressSpace
    {
        private bool _ime;
        private readonly bool _gbc;
        private int _interruptFlag = 0xe1;
        private int _interruptEnabled;
        private int _pendingEnableInterrupts = -1;
        private int _pendingDisableInterrupts = -1;

        public InterruptManager(bool gbc)
        {
            _gbc = gbc;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteBool(_ime);
            writer.WriteByte(_interruptFlag);
            writer.WriteByte(_interruptEnabled);
            writer.WriteInt32(_pendingEnableInterrupts);
            writer.WriteInt32(_pendingDisableInterrupts);
        }

        internal void LoadState(state.StateReader reader)
        {
            var ime = reader.ReadBool();
            var interruptFlag = reader.ReadByte();
            var interruptEnabled = reader.ReadByte();
            var pendingEnableInterrupts = reader.ReadInt32();
            var pendingDisableInterrupts = reader.ReadInt32();
            if ((interruptFlag & 0xe0) != 0xe0 || pendingEnableInterrupts < -1 ||
                pendingEnableInterrupts > 1 || pendingDisableInterrupts < -1 ||
                pendingDisableInterrupts > 1 ||
                pendingEnableInterrupts != -1 && pendingDisableInterrupts != -1)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            _ime = ime;
            _interruptFlag = interruptFlag;
            _interruptEnabled = interruptEnabled;
            _pendingEnableInterrupts = pendingEnableInterrupts;
            _pendingDisableInterrupts = pendingDisableInterrupts;
        }

        public void EnableInterrupts(bool withDelay)
        {
            _pendingDisableInterrupts = -1;
            if (withDelay)
            {
                if (_pendingEnableInterrupts == -1)
                {
                    _pendingEnableInterrupts = 1;
                }
            }
            else
            {
                _pendingEnableInterrupts = -1;
                _ime = true;
            }
        }

        public void DisableInterrupts(bool withDelay)
        {
            _pendingEnableInterrupts = -1;
            if (withDelay && _gbc)
            {
                if (_pendingDisableInterrupts == -1)
                {
                    _pendingDisableInterrupts = 1;
                }
            }
            else
            {
                _pendingDisableInterrupts = -1;
                _ime = false;
            }
        }

        public void RequestInterrupt(InterruptType type) => _interruptFlag |= 1 << type.Ordinal;
        public void ClearInterrupt(InterruptType type) => _interruptFlag &= ~(1 << type.Ordinal);

        public void OnInstructionFinished()
        {
            if (_pendingEnableInterrupts != -1)
            {
                if (_pendingEnableInterrupts-- == 0)
                {
                    EnableInterrupts(false);
                }
            }

            if (_pendingDisableInterrupts != -1)
            {
                if (_pendingDisableInterrupts-- == 0)
                {
                    DisableInterrupts(false);
                }
            }
        }

        public bool IsIme() => _ime;
        public bool IsInterruptRequested() => (_interruptFlag & _interruptEnabled) != 0;
        public bool IsHaltBug() => (_interruptFlag & _interruptEnabled & 0x1f) != 0 && !_ime;
        public bool Accepts(int address) => address == 0xff0f || address == 0xffff;

        public void SetByte(int address, int value)
        {
            switch (address)
            {
                case 0xff0f:
                    _interruptFlag = value | 0xe0;
                    break;

                case 0xffff:
                    _interruptEnabled = value;
                    break;
            }
        }

        public int GetByte(int address)
        {
            switch (address)
            {
                case 0xff0f:
                    return _interruptFlag;

                case 0xffff:
                    return _interruptEnabled;

                default:
                    return 0xff;
            }
        }

        public class InterruptType
        {
            public static InterruptType VBlank = new InterruptType(0x0040, 0);
            public static InterruptType Lcdc = new InterruptType(0x0048, 1);
            public static InterruptType Timer = new InterruptType(0x0050, 2);
            public static InterruptType Serial = new InterruptType(0x0058, 3);
            public static InterruptType P1013 = new InterruptType(0x0060, 4);

            public static readonly InterruptType[] All = { VBlank, Lcdc, Timer, Serial, P1013 };

            public int Ordinal { get; }

            public int Handler { get; }

            private InterruptType(int handler, int ordinal)
            {
                Ordinal = ordinal;
                Handler = handler;
            }

            public static IEnumerable<InterruptType> Values()
            {
                yield return VBlank;
                yield return Lcdc;
                yield return Timer;
                yield return Serial;
                yield return P1013;
            }
        }
    }
}
