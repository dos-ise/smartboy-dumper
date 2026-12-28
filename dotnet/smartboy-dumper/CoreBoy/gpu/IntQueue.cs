using System;

namespace CoreBoy.gpu
{
    public class IntQueue
    {
        private int[] _buffer;
        private int _head;
        private int _count;

        public IntQueue(int capacity)
        {
            _buffer = new int[Math.Max(capacity, 1)];
            _head = 0;
            _count = 0;
        }

        public int Size() => _count;

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_count);
            writer.WriteInt32(_buffer.Length);
            for (var i = 0; i < _buffer.Length; i++)
            {
                writer.WriteInt32(_buffer[i]);
            }

            writer.WriteInt32(_head);
        }

        internal void LoadState(state.StateReader reader)
        {
            var count = reader.ReadInt32();
            var capacity = reader.ReadInt32();
            if (capacity < 1 || capacity > 256 || count < 0 || count > capacity)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            var buffer = new int[capacity];
            for (var i = 0; i < capacity; i++)
            {
                buffer[i] = reader.ReadInt32();
            }

            var head = reader.ReadInt32();
            if (head < 0 || head >= capacity)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            _buffer = buffer;
            _count = count;
            _head = head;
        }

        public void Enqueue(int value)
        {
            if (_count == _buffer.Length)
            {
                Grow();
            }

            var tail = _head + _count;
            var length = _buffer.Length;
            if (tail >= length)
            {
                tail -= length;
            }

            _buffer[tail] = value;
            _count++;
        }

        public int Dequeue()
        {
            if (_count == 0)
            {
                throw new InvalidOperationException("Queue is empty.");
            }

            var value = _buffer[_head];
            var next = _head + 1;
            _head = next == _buffer.Length ? 0 : next;
            _count--;
            return value;
        }

        public int Get(int index)
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var position = _head + index;
            var length = _buffer.Length;
            if (position >= length)
            {
                position -= length;
            }

            return _buffer[position];
        }

        public void Set(int index, int value)
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var position = _head + index;
            var length = _buffer.Length;
            if (position >= length)
            {
                position -= length;
            }

            _buffer[position] = value;
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        private void Grow()
        {
            var newBuffer = new int[_buffer.Length * 2];
            for (var i = 0; i < _count; i++)
            {
                var position = _head + i;
                if (position >= _buffer.Length)
                {
                    position -= _buffer.Length;
                }

                newBuffer[i] = _buffer[position];
            }

            _buffer = newBuffer;
            _head = 0;
        }
    }
}
