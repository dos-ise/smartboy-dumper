using System;
using System.Collections.Generic;

namespace CoreBoy.memory
{
    public class MemoryRegisters : IAddressSpace
    {
        private readonly Dictionary<int, int> _addressIndex;
        private readonly int[] _values;
        private readonly RegisterType[] _types;

        public MemoryRegisters(params IRegister[] registers)
        {
            _addressIndex = new Dictionary<int, int>(registers.Length);
            _types = new RegisterType[registers.Length];
            _values = new int[registers.Length];
            for (var i = 0; i < registers.Length; i++)
            {
                var r = registers[i];
                if (_addressIndex.ContainsKey(r.Address))
                {
                    throw new ArgumentException($"Two registers with the same address: {r.Address}");
                }

                _addressIndex.Add(r.Address, i);
                _types[i] = r.Type;
            }
        }

        private MemoryRegisters(MemoryRegisters original)
        {
            _addressIndex = original._addressIndex;
            _types = original._types;
            _values = (int[])original._values.Clone();
        }

        private int IndexOf(IRegister reg)
        {
            if (!_addressIndex.TryGetValue(reg.Address, out var index))
            {
                throw new ArgumentException("Not valid register: " + reg);
            }

            return index;
        }

        internal int[] Values => _values;

        internal void SaveState(state.StateWriter writer) => writer.WriteIntArray(_values);

        internal void LoadState(state.StateReader reader) => reader.ReadIntArrayInto(_values, 0, _values.Length);

        public int Get(IRegister reg) => _values[IndexOf(reg)];

        public void Put(IRegister reg, int value) => _values[IndexOf(reg)] = value;

        public MemoryRegisters Freeze() => new MemoryRegisters(this);

        public int PreIncrement(IRegister reg)
        {
            var index = IndexOf(reg);
            var value = _values[index] + 1;
            _values[index] = value;
            return value;
        }

        public bool Accepts(int address) => _addressIndex.ContainsKey(address);

        public void SetByte(int address, int value)
        {
            if (!_addressIndex.TryGetValue(address, out var index))
            {
                throw new KeyNotFoundException(address.ToString());
            }

            var type = _types[index];
            if (type == RegisterType.W || type == RegisterType.RW)
            {
                _values[index] = value;
            }
        }

        public int GetByte(int address)
        {
            if (!_addressIndex.TryGetValue(address, out var index))
            {
                throw new KeyNotFoundException(address.ToString());
            }

            var type = _types[index];
            return type == RegisterType.R || type == RegisterType.RW ? _values[index] : 0xff;
        }
    }
}
