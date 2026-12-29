using System;

namespace CoreBoy.memory
{
    public class Ram : IAddressSpace
    {
        private readonly int[] _space;
        private readonly int _length;
        private readonly int _offset;

        public Ram(int offset, int length)
        {
            _space = new int[length];
            _length = length;
            _offset = offset;
        }

        internal int[] RawSpace => _space;
        internal int Offset => _offset;
        internal int Size => _length;

        internal void SaveState(state.StateWriter writer) => writer.WriteByteIntArray(_space);

        internal void LoadState(state.StateReader reader)
        {
            reader.ReadByteIntArrayInto(_space, 0, _space.Length);
        }

        public bool Accepts(int address) => address >= _offset && address < _offset + _length;
        public void SetByte(int address, int value) => _space[address - _offset] = value;

        public int GetByte(int address)
        {
            var index = address - _offset;
            if (index < 0 || index >= _space.Length)
            {
                throw new IndexOutOfRangeException("Address: " + address);
            }

            return _space[index];
        }
    }
}