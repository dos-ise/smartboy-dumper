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
