using System;

namespace CoreBoy.memory.cart.type
{
    public class Rom : IAddressSpace
    {
        private readonly int[] _rom;

        public Rom(int[] rom, CartridgeType type, int romBanks, int ramBanks)
        {
            _rom = new int[romBanks * 0x4000];
            Array.Copy(rom, _rom, Math.Min(rom.Length, _rom.Length));
            for (var i = rom.Length; i < _rom.Length; i++)
            {
                _rom[i] = 0xff;
            }
        }

        public bool Accepts(int address) => address >= 0x0000 && address < 0x8000 || address >= 0xa000 && address < 0xc000;

        public void SetByte(int address, int value)
        {
        }

        public int GetByte(int address)
        {
            if (address >= 0x0000 && address < 0x8000)
            {
                return _rom[address];
            }

            return 0;
        }

        internal void SaveState(state.StateWriter writer)
        {
        }

        internal void LoadState(state.StateReader reader)
        {
            reader.EnsureEnd();
        }
    }
}