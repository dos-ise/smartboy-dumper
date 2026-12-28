using System;
using System.Text;

namespace CoreBoy.gpu
{
    public class ColorPalette : IAddressSpace
    {
        private readonly int _indexAddress;
        private readonly int _dataAddress;
        private int _index;
        private bool _autoIncrement;

        private readonly int[] _palettes = new int[8 * 4];

        public ColorPalette(int offset)
        {
            _indexAddress = offset;
            _dataAddress = offset + 1;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteByte(_index);
            writer.WriteBool(_autoIncrement);
            writer.WriteIntArray(_palettes);
        }

        internal void LoadState(state.StateReader reader)
        {
            _index = reader.ReadByte() & 0x3f;
            _autoIncrement = reader.ReadBool();
            reader.ReadIntArrayInto(_palettes, 0, _palettes.Length);
        }

        public bool Accepts(int address) => address == _indexAddress || address == _dataAddress;

        public void SetByte(int address, int value)
        {
            if (address == _indexAddress)
            {
                _index = value & 0x3f;
                _autoIncrement = (value & (1 << 7)) != 0;
            }
            else if (address == _dataAddress)
            {
                var slot = ((_index / 8) * 4) + ((_index % 8) / 2);
                var color = _palettes[slot];
                if ((_index & 1) == 0)
                {
                    color = (color & 0xff00) | value;
                }
                else
                {
                    color = (color & 0x00ff) | (value << 8);
                }
                _palettes[slot] = color;
                if (_autoIncrement)
                {
                    _index = (_index + 1) & 0x3f;
                }
            }
            else
            {
                throw new InvalidOperationException();
            }
        }

        public int GetByte(int address)
        {
            if (address == _indexAddress)
            {
                return _index | (_autoIncrement ? 0x80 : 0x00) | 0x40;
            }

            if (address != _dataAddress)
            {
                throw new ArgumentException();
            }

            var color = _palettes[((_index / 8) * 4) + ((_index % 8) / 2)];
            if ((_index & 1) == 0)
            {
                return color & 0xff;
            }

            return (color >> 8) & 0xff;
        }

        public int GetColor(int palette, int color) => _palettes[(palette * 4) + color];

        public override string ToString()
        {
            var b = new StringBuilder();
            for (var i = 0; i < 8; i++)
            {
                b.Append(i).Append(": ");
                for (var c = 0; c < 4; c++)
                {
                    b.Append($"{_palettes[(i * 4) + c]:X4}").Append(' ');
                }

                b[^1] = '\n';
            }

            return b.ToString();
        }

        public void FillWithFf()
        {
            for (var i = 0; i < _palettes.Length; i++)
            {
                _palettes[i] = 0x7fff;
            }
        }
    }
}
