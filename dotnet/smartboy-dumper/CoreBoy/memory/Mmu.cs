using System.Collections.Generic;

namespace CoreBoy.memory
{
    public class Mmu : IAddressSpace
    {
        private static readonly IAddressSpace Void = new VoidAddressSpace();
        private readonly List<IAddressSpace> _spaces = new List<IAddressSpace>();
        private readonly IAddressSpace?[] _addressSpaceCache = new IAddressSpace?[0x10000];

        public void AddAddressSpace(IAddressSpace space)
        {
            _spaces.Add(space);
            for (var address = 0; address < _addressSpaceCache.Length; address++)
            {
                if (_addressSpaceCache[address] == null && space.Accepts(address))
                {
                    _addressSpaceCache[address] = space;
                }
            }
        }

        public bool Accepts(int address) => true;
        public void SetByte(int address, int value)
        {
            var space = _addressSpaceCache[address];
            if (space == null)
            {
                space = GetSpace(address);
                _addressSpaceCache[address] = space;
            }
            space.SetByte(address, value);
        }

        public int GetByte(int address)
        {
            var space = _addressSpaceCache[address];
            if (space == null)
            {
                space = GetSpace(address);
                _addressSpaceCache[address] = space;
            }
            return space.GetByte(address);
        }

        private IAddressSpace GetSpace(int address)
        {
            foreach (var s in _spaces)
            {
                if (s.Accepts(address))
                {
                    return s;
                }
            }

            return Void;
        }
    }
}