using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace CoreBoy.state
{
    public sealed class StateWriter
    {
        private readonly MemoryStream _stream = new MemoryStream();

        public int Length => (int)_stream.Length;

        public byte[] ToArray() => _stream.ToArray();

        public void WriteByte(int value)
        {
            if ((uint)value > 0xff)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _stream.WriteByte((byte)value);
        }

        public void WriteBool(bool value) => _stream.WriteByte(value ? (byte)1 : (byte)0);

        public void WriteUInt16(int value)
        {
            if ((uint)value > 0xffff)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            Span<byte> buffer = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, (ushort)value);
            _stream.Write(buffer);
        }

        public void WriteInt32(int value)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
            _stream.Write(buffer);
        }

        public void WriteInt64(long value)
        {
            Span<byte> buffer = stackalloc byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
            _stream.Write(buffer);
        }

        public void WriteBytes(byte[] bytes)
        {
            _stream.Write(bytes, 0, bytes.Length);
        }

        public void WriteByteArray(byte[] bytes)
        {
            WriteInt32(bytes.Length);
            WriteBytes(bytes);
        }

        public void WriteIntArray(int[] values)
        {
            WriteIntArray(values, 0, values.Length);
        }

        public void WriteIntArray(int[] values, int offset, int count)
        {
            WriteInt32(count);
            for (var i = 0; i < count; i++)
            {
                WriteInt32(values[offset + i]);
            }
        }

        public void WriteByteIntArray(int[] values, int offset, int count)
        {
            WriteInt32(count);
            for (var i = 0; i < count; i++)
            {
                WriteByte(values[offset + i] & 0xff);
            }
        }

        public void WriteByteIntArray(int[] values)
        {
            WriteByteIntArray(values, 0, values.Length);
        }

        public void WriteString(string? value, int length)
        {
            var bytes = new byte[length];
            if (!string.IsNullOrEmpty(value))
            {
                var source = Encoding.Latin1.GetBytes(value);
                Array.Copy(source, bytes, Math.Min(source.Length, length));
            }

            WriteBytes(bytes);
        }

        public void WriteSection(ushort id, Action<StateWriter> write)
        {
            var payload = new StateWriter();
            write(payload);
            var bytes = payload.ToArray();
            WriteUInt16(id);
            WriteInt32(bytes.Length);
            WriteBytes(bytes);
        }
    }
}
