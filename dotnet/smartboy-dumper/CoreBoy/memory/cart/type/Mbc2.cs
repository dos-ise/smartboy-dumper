using CoreBoy.memory.cart.battery;

using System.IO;

namespace CoreBoy.memory.cart.type
{
    public class Mbc2 : IAddressSpace
    {
        private readonly int[] _cartridge;
        private readonly int[] _ram;
        private readonly IBattery _battery;
        private int _selectedRomBank = 1;
        private bool _ramWriteEnabled;

        public Mbc2(int[] cartridge, CartridgeType type, IBattery battery, int romBanks)
        {
            _cartridge = cartridge;
            _ram = new int[0x0200];
            for (var i = 0; i < _ram.Length; i++)
            {
                _ram[i] = 0xff;
            }

            _battery = battery;
            battery.LoadRam(_ram);
        }

        public bool Accepts(int address) => address >= 0x0000 && address < 0x8000 || address >= 0xa000 && address < 0xc000;

        public void SetByte(int address, int value)
        {
            if (address >= 0x0000 && address < 0x2000)
            {
                if ((address & 0x0100) == 0)
                {
                    _ramWriteEnabled = (value & 0b1010) != 0;
                    if (!_ramWriteEnabled)
                    {
                        _battery.SaveRam(_ram);
                    }
                }
            }
            else if (address >= 0x2000 && address < 0x4000)
            {
                if ((address & 0x0100) != 0)
                {
                    var bank = value & 0b00001111;
                    _selectedRomBank = bank == 0 ? 1 : bank;
                }
            }
            else if (address >= 0xa000 && address < 0xc000 && _ramWriteEnabled)
            {
                var ramAddress = GetRamAddress(address);
                if (ramAddress < _ram.Length)
                {
                    _ram[ramAddress] = value & 0x0f;
                }
            }
        }

        public int GetByte(int address)
        {
            if (address >= 0x0000 && address < 0x4000)
            {
                return GetRomByte(0, address);
            }

            if (address >= 0x4000 && address < 0x8000)
            {
                return GetRomByte(_selectedRomBank, address - 0x4000);
            }

            if (address >= 0xa000 && address < 0xb000)
            {
                var ramAddress = GetRamAddress(address);
                if (ramAddress < _ram.Length)
                {
                    return _ram[ramAddress] | 0xf0;
                }

                return 0xff;
            }

            return 0xff;
        }

        private int GetRomByte(int bank, int address)
        {
            var cartOffset = bank * 0x4000 + address;
            if (cartOffset < _cartridge.Length)
            {
                return _cartridge[cartOffset];
            }

            return 0xff;
        }

        private static int GetRamAddress(int address) => address - 0xa000;

        internal void SaveSramState(state.StateWriter writer)
        {
            var ram = new int[_ram.Length];
            for (var i = 0; i < ram.Length; i++)
            {
                ram[i] = _ram[i] & 0x0f;
            }

            writer.WriteByteIntArray(ram);
        }

        internal void LoadSramState(state.StateReader reader)
        {
            reader.ReadByteIntArrayInto(_ram, 0, _ram.Length);
            reader.EnsureEnd();
        }

        internal void SaveBattery() => _battery.SaveRam(_ram);

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_selectedRomBank);
            writer.WriteBool(_ramWriteEnabled);
        }

        internal void LoadState(state.StateReader reader)
        {
            LoadStateContent(reader);
            reader.EnsureEnd();
        }

        internal void LoadStateContent(state.StateReader reader)
        {
            _selectedRomBank = reader.ReadRange(0x0f);
            if (_selectedRomBank == 0)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            _ramWriteEnabled = reader.ReadBool();
        }
    }
}