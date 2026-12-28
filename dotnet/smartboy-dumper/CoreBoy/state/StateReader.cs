using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace CoreBoy.state
{
    public sealed class StateReader
    {
        private readonly byte[] _data;
        private readonly int _end;
        private int _position;

        public StateReader(byte[] data) : this(data, 0, data.Length)
        {
        }

        public StateReader(byte[] data, int offset, int length)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (offset < 0 || length < 0 || offset > data.Length - length)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            _data = data;
            _position = offset;
            _end = offset + length;
        }

        public int Position => _position;

        public int Remaining => _end - _position;

        public bool IsAtEnd => _position >= _end;

        private void Require(int count)
        {
            if (count < 0 || _end - _position < count)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }
        }

        public int ReadByte()
        {
            Require(1);
            return _data[_position++];
        }

        public bool ReadBool()
        {
            var value = ReadByte();
            if (value > 1)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }

            return value == 1;
        }

        public int ReadUInt16()
        {
            Require(2);
            var value = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(_position, 2));
            _position += 2;
            return value;
        }

        public int ReadInt32()
        {
            Require(4);
            var value = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_position, 4));
            _position += 4;
            return value;
        }

        public long ReadInt64()
        {
            Require(8);
            var value = BinaryPrimitives.ReadInt64LittleEndian(_data.AsSpan(_position, 8));
            _position += 8;
            return value;
        }

        public int ReadCount(int maxCount)
        {
            var count = ReadInt32();
            if (count < 0 || count > maxCount)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }

            return count;
        }

        public byte[] ReadBytes(int length)
        {
            Require(length);
            var result = new byte[length];
            Array.Copy(_data, _position, result, 0, length);
            _position += length;
            return result;
        }

        public byte[] ReadByteArray(int maxLength)
        {
            var length = ReadCount(maxLength);
            return ReadBytes(length);
        }

        public void ReadInto(int[] target, int offset, int count)
        {
            Require(count);
            for (var i = 0; i < count; i++)
            {
                target[offset + i] = ReadByte();
            }
        }

        public void ReadByteIntArrayInto(int[] target, int offset, int count)
        {
            var length = ReadCount(count);
            if (length != count)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }

            ReadInto(target, offset, count);
        }

        public int[] ReadIntArray(int maxLength)
        {
            var length = ReadCount(maxLength);
            var result = new int[length];
            for (var i = 0; i < length; i++)
            {
                result[i] = ReadInt32();
            }

            return result;
        }

        public void ReadIntArrayInto(int[] target, int offset, int count)
        {
            var length = ReadCount(count);
            if (length != count)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }

            for (var i = 0; i < count; i++)
            {
                target[offset + i] = ReadInt32();
            }
        }

        public string ReadString(int length)
        {
            var bytes = ReadBytes(length);
            var actualLength = 0;
            while (actualLength < bytes.Length && bytes[actualLength] != 0)
            {
                actualLength++;
            }

            return Encoding.Latin1.GetString(bytes, 0, actualLength);
        }

        public int ReadRange(int maxInclusive)
        {
            var value = ReadInt32();
            if (value < 0 || value > maxInclusive)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }

            return value;
        }

        public void EnsureEnd()
        {
            if (_position != _end)
            {
                throw new InvalidDataException("The save state file is damaged.");
            }
        }
    }
}
