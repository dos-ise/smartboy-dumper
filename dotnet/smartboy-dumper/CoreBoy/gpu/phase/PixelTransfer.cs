using CoreBoy.memory;

namespace CoreBoy.gpu.phase
{
    public class PixelTransfer : IGpuPhase
    {
        private readonly IPixelFifo _fifo;
        private readonly Fetcher _fetcher;
        private readonly MemoryRegisters _r;
        private readonly Lcdc _lcdc;
        private readonly bool _gbc;
        private OamSearch.SpritePosition[] _sprites;
        private int _spriteCount;
        private int _droppedPixels;
        private int _x;
        private bool _window;
        private int _scx;
        private int _scy;
        private int _ly;
        private int _wy;
        private int _wx;
        private int _scxMod8;
        private bool _bgEnabled;
        private bool _windowEnabled;
        private bool _objEnabled;
        private bool _modeCheck;

        public PixelTransfer(IAddressSpace videoRam0, IAddressSpace videoRam1, IAddressSpace oemRam, IDisplay display,
            Lcdc lcdc, MemoryRegisters r, bool gbc, ColorPalette bgPalette, ColorPalette oamPalette)
        {
            _r = r;
            _lcdc = lcdc;
            _gbc = gbc;

            _fifo = gbc
                ? (IPixelFifo) new ColorPixelFifo(lcdc, display, bgPalette, oamPalette)
                : new DmgPixelFifo(display, r);

            _fetcher = new Fetcher(_fifo, videoRam0, videoRam1, oemRam, lcdc, r, gbc);
        }

        public PixelTransfer Start(OamSearch.SpritePosition[] sprites, int spriteCount)
        {
            _sprites = sprites;
            _spriteCount = spriteCount;
            _droppedPixels = 0;
            _x = 0;
            _window = false;

            _scx = _r.GetFast(GpuRegister.Scx);
            _scy = _r.GetFast(GpuRegister.Scy);
            _ly = _r.GetFast(GpuRegister.Ly);
            _wy = _r.GetFast(GpuRegister.Wy);
            _wx = _r.GetFast(GpuRegister.Wx);
            _scxMod8 = _scx & 7;

            _bgEnabled = _lcdc.IsBgAndWindowDisplay();
            _windowEnabled = _lcdc.IsWindowDisplay();
            _objEnabled = _lcdc.IsObjDisplay();
            _modeCheck = _gbc || _bgEnabled;

            _fetcher.Init();
            if (_modeCheck)
            {
                StartFetchingBackground();
            }
            else
            {
                _fetcher.FetchingDisabled();
            }

            return this;
        }

        public bool Tick()
        {
            _fetcher.Tick();
            if (_modeCheck)
            {
                if (_fifo.GetLength() <= 8)
                {
                    return true;
                }

                if (_droppedPixels < _scxMod8)
                {
                    _fifo.DropPixel();
                    _droppedPixels++;
                    return true;
                }

                if (!_window && _windowEnabled && _ly >= _wy && _x == _wx - 7)
                {
                    _window = true;
                    StartFetchingWindow();
                    return true;
                }
            }

            if (_objEnabled)
            {
                if (_fetcher.SpriteInProgress())
                {
                    return true;
                }

                var spriteAdded = false;
                for (var i = 0; i < _spriteCount; i++)
                {
                    var s = _sprites[i];
                    if (s.Consumed)
                    {
                        continue;
                    }

                    var sx = s.GetX();
                    if (_x == 0 && sx < 8)
                    {
                        _fetcher.AddSprite(s, 8 - sx, i);
                        spriteAdded = true;
                        s.Consumed = true;
                    }
                    else if (sx - 8 == _x)
                    {
                        _fetcher.AddSprite(s, 0, i);
                        spriteAdded = true;
                        s.Consumed = true;
                    }

                    if (spriteAdded)
                    {
                        return true;
                    }
                }
            }

            _fifo.PutPixelToScreen();
            if (++_x == 160)
            {
                return false;
            }

            return true;
        }

        internal void SaveState(state.StateWriter writer)
        {
            writer.WriteInt32(_spriteCount);
            writer.WriteInt32(_droppedPixels);
            writer.WriteInt32(_x);
            writer.WriteBool(_window);
            writer.WriteInt32(_scx);
            writer.WriteInt32(_scy);
            writer.WriteInt32(_ly);
            writer.WriteInt32(_wy);
            writer.WriteInt32(_wx);
            writer.WriteInt32(_scxMod8);
            writer.WriteBool(_bgEnabled);
            writer.WriteBool(_windowEnabled);
            writer.WriteBool(_objEnabled);
            writer.WriteBool(_modeCheck);
            _fifo.SaveState(writer);
            _fetcher.SaveState(writer);
        }

        internal void LoadState(state.StateReader reader, OamSearch.SpritePosition[] sprites)
        {
            _sprites = sprites;
            _spriteCount = reader.ReadRange(sprites.Length);
            _droppedPixels = reader.ReadInt32();
            _x = reader.ReadInt32();
            _window = reader.ReadBool();
            _scx = reader.ReadInt32();
            _scy = reader.ReadInt32();
            _ly = reader.ReadInt32();
            _wy = reader.ReadInt32();
            _wx = reader.ReadInt32();
            _scxMod8 = reader.ReadInt32();
            _bgEnabled = reader.ReadBool();
            _windowEnabled = reader.ReadBool();
            _objEnabled = reader.ReadBool();
            _modeCheck = reader.ReadBool();
            _fifo.LoadState(reader);
            _fetcher.LoadState(reader);
            _fetcher.RestoreSpriteReference(sprites);
        }

        private void StartFetchingBackground()
        {
            var bgX = _scx / 0x08;
            var bgY = (_scy + _ly) % 0x100;

            _fetcher.StartFetching(_lcdc.GetBgTileMapDisplay() + (bgY / 0x08) * 0x20, _lcdc.GetBgWindowTileData(), bgX,
                _lcdc.IsBgWindowTileDataSigned(), bgY % 0x08);
        }

        private void StartFetchingWindow()
        {
            var winX = (_x - _wx + 7) / 0x08;
            var winY = _ly - _wy;

            _fetcher.StartFetching(_lcdc.GetWindowTileMapDisplay() + (winY / 0x08) * 0x20, _lcdc.GetBgWindowTileData(),
                winX, _lcdc.IsBgWindowTileDataSigned(), winY % 0x08);
        }
    }
}

