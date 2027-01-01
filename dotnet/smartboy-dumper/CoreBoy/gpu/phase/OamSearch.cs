using CoreBoy.memory;

namespace CoreBoy.gpu.phase
{
    public sealed class OamSearch : IGpuPhase
    {
        private enum State
        {
            ReadingY,
            ReadingX
        }

        public sealed class SpritePosition
        {
            public bool Consumed { get; set; }

            public int GetX() => _x;
            public int GetY() => _y;
            public int GetAddress() => _address;

            public void Set(int x, int y, int address)
            {
                _x = x;
                _y = y;
                _address = address;
                Consumed = false;
            }

            private int _x;
            private int _y;
            private int _address;
        }

        private readonly IAddressSpace _oemRam;
        private readonly MemoryRegisters _registers;
        private readonly SpritePosition[] _sprites;
        private readonly Lcdc _lcdc;
        private int _spritePosIndex;
        private State _state;
        private int _spriteY;
        private int _spriteX;
        private int _i;

        public OamSearch(IAddressSpace oemRam, Lcdc lcdc, MemoryRegisters registers)
        {
            _oemRam = oemRam;
            _lcdc = lcdc;
            _registers = registers;
            _sprites = new SpritePosition[10];
            for (var j = 0; j < _sprites.Length; j++)
            {
                _sprites[j] = new SpritePosition();
            }
        }

        public OamSearch Start()
        {
            _spritePosIndex = 0;
            _state = State.ReadingY;
            _spriteY = 0;
            _spriteX = 0;
            _i = 0;
            return this;
        }

        public bool Tick()
        {
            var spriteAddress = 0xfe00 + 4 * _i;
            switch (_state)
            {
                case State.ReadingY:
                    _spriteY = _oemRam.GetByte(spriteAddress);
                    _state = State.ReadingX;
                    break;

                case State.ReadingX:
                    _spriteX = _oemRam.GetByte(spriteAddress + 1);
                    if (_spritePosIndex < _sprites.Length && Between(_spriteY, _registers.GetFast(GpuRegister.Ly) + 16,
                            _spriteY + _lcdc.GetSpriteHeight()))
                    {
                        _sprites[_spritePosIndex++].Set(_spriteX, _spriteY, spriteAddress);
                    }

                    _i++;
                    _state = State.ReadingY;
                    break;
            }

            return _i < 40;
        }

        public bool TickTo(int ticksInLine, int limit)
        {
            var remaining = 2 * (40 - _i) - (_state == State.ReadingX ? 1 : 0);
            if (remaining > ticksInLine)
            {
                remaining = ticksInLine;
            }

            if (remaining <= 0)
            {
                return _i < 40;
            }

            var lineY = _registers.GetFast(GpuRegister.Ly) + 16;
            var height = _lcdc.GetSpriteHeight();
            var spriteCount = _sprites.Length;
            var spritePosIndex = _spritePosIndex;
            var state = _state;
            var spriteY = _spriteY;
            var spriteX = _spriteX;
            var i = _i;
            for (var t = 0; t < remaining; t++)
            {
                var spriteAddress = 0xfe00 + 4 * i;
                if (state == State.ReadingY)
                {
                    spriteY = _oemRam.GetByte(spriteAddress);
                    state = State.ReadingX;
                }
                else
                {
                    spriteX = _oemRam.GetByte(spriteAddress + 1);
                    if (spritePosIndex < spriteCount && Between(spriteY, lineY, spriteY + height))
                    {
                        _sprites[spritePosIndex++].Set(spriteX, spriteY, spriteAddress);
                    }

                    i++;
                    state = State.ReadingY;
                }
            }

            _spritePosIndex = spritePosIndex;
            _state = state;
            _spriteY = spriteY;
            _spriteX = spriteX;
            _i = i;
            return _i < 40;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_spritePosIndex);
            writer.WriteBool(_state == State.ReadingX);
            writer.WriteInt32(_spriteY);
            writer.WriteInt32(_spriteX);
            writer.WriteInt32(_i);
            foreach (var sprite in _sprites)
            {
                writer.WriteInt32(sprite.GetX());
                writer.WriteInt32(sprite.GetY());
                writer.WriteInt32(sprite.GetAddress());
                writer.WriteBool(sprite.Consumed);
            }
        }

        internal void LoadState(state.StateReader reader)
        {
            _spritePosIndex = reader.ReadRange(_sprites.Length);
            _state = reader.ReadBool() ? State.ReadingX : State.ReadingY;
            _spriteY = reader.ReadRange(255);
            _spriteX = reader.ReadRange(255);
            _i = reader.ReadRange(40);
            for (var index = 0; index < _sprites.Length; index++)
            {
                var sprite = _sprites[index];
                var x = reader.ReadRange(255);
                var y = reader.ReadRange(255);
                var address = reader.ReadRange(0xfe9f);
                var consumed = reader.ReadBool();
                if (address != 0 && (address < 0xfe00 || address > 0xfe9c || (address - 0xfe00) % 4 != 0) ||
                    index < _spritePosIndex && address == 0)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                sprite.Set(x, y, address);

                sprite.Consumed = consumed;
            }

        }

        public SpritePosition[] GetSprites()
        {
            return _sprites;
        }

        public int GetSpriteCount()
        {
            return _spritePosIndex;
        }

        private static bool Between(int from, int x, int to)
        {
            return from <= x && x < to;
        }
    }
}
