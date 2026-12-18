using System;

namespace CoreBoy.gpu
{
    // Fixed-capacity circular buffer of ints with O(1) Enqueue/Dequeue/Get/Set.
    // The previous implementation backed these with System.Collections.Generic.Queue,
    // whose Get/Set called ToArray() on every access, allocating a new array (and for
    // Set, a whole new queue) per call. That allocation was the dominant cost during
    // sprite rendering and is replaced here with a plain int[] ring buffer.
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

            var tail = (_head + _count) % _buffer.Length;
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
            _head = (_head + 1) % _buffer.Length;
            _count--;
            return value;
        }

        public int Get(int index)
        {
            if (index < 0 || index >= _count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _buffer[(_head + index) % _buffer.Length];
        }

        public void Set(int index, int value)
        {
            if (index < 0 || index >= _count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            _buffer[(_head + index) % _buffer.Length] = value;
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
                newBuffer[i] = _buffer[(_head + i) % _buffer.Length];
            }

            _buffer = newBuffer;
            _head = 0;
        }
    }
}