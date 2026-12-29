using System.IO;

namespace CoreBoy.gpu
{
    public class ColorPixelFifo : IPixelFifo
    {
        private readonly IntQueue _pixels = new IntQueue(16);
        private readonly IntQueue _palettes = new IntQueue(16);
        private readonly IntQueue _priorities = new IntQueue(16);
        private readonly Lcdc _lcdc;
        private readonly IDisplay _display;
        private readonly ColorPalette _bgPalette;
        private readonly ColorPalette _oamPalette;

        public ColorPixelFifo(Lcdc lcdc, IDisplay display, ColorPalette bgPalette, ColorPalette oamPalette)
        {
            _lcdc = lcdc;
            _display = display;
            _bgPalette = bgPalette;
            _oamPalette = oamPalette;
        }

        public void SaveState(state.StateWriter writer)
        {
            _pixels.SaveState(writer);
            _palettes.SaveState(writer);
            _priorities.SaveState(writer);
        }

        public void LoadState(state.StateReader reader)
        {
            _pixels.LoadState(reader);
            _palettes.LoadState(reader);
            _priorities.LoadState(reader);
            if (_pixels.Size() != _palettes.Size() || _pixels.Size() != _priorities.Size())
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }
        }

        public int GetLength() => _pixels.Size();
        public void PutPixelToScreen() => _display.PutColorPixel(DequeuePixel());

        private int DequeuePixel()
        {
            return GetColor(_priorities.Dequeue(), _palettes.Dequeue(), _pixels.Dequeue());
        }

        public void DropPixel() => DequeuePixel();

        public void Enqueue8Pixels(int[] pixelLine, TileAttributes tileAttributes)
        {
            var palette = tileAttributes.GetColorPaletteIndex();
            var priority = tileAttributes.IsPriority() ? 100 : -1;
            for (var i = 0; i < 8; i++)
            {
                _pixels.Enqueue(pixelLine[i]);
                _palettes.Enqueue(palette);
                _priorities.Enqueue(priority);
            }
        }

        public void SetOverlay(int[] pixelLine, int offset, TileAttributes spriteAttr, int oamIndex)
        {
            var spritePriority = spriteAttr.IsPriority();
            var spritePalette = spriteAttr.GetColorPaletteIndex();
            var bgAndWindowDisplay = _lcdc.IsBgAndWindowDisplay();

            for (var j = offset; j < pixelLine.Length; j++)
            {
                var p = pixelLine[j];
                var i = j - offset;
                if (p == 0)
                {
                    continue;
                }

                var oldPriority = _priorities.Get(i);
                var put = false;
                if ((oldPriority == -1 || oldPriority == 100) && !bgAndWindowDisplay)
                {
                    put = true;
                }
                else if (oldPriority == 100)
                {
                    put = _pixels.Get(i) == 0;
                }
                else if (oldPriority == -1 && !spritePriority)
                {
                    put = true;
                }
                else if (oldPriority == -1 && spritePriority && _pixels.Get(i) == 0)
                {
                    put = true;
                }
                else if (oldPriority >= 0 && oldPriority < 10)
                {
                    put = oldPriority > oamIndex;
                }

                if (put)
                {
                    _pixels.Set(i, p);
                    _palettes.Set(i, spritePalette);
                    _priorities.Set(i, oamIndex);
                }
            }
        }

        public void Clear()
        {
            _pixels.Clear();
            _palettes.Clear();
            _priorities.Clear();
        }

        private int GetColor(int priority, int palette, int color)
        {
            return priority >= 0 && priority < 10
                ? _oamPalette.GetColor(palette, color)
                : _bgPalette.GetColor(palette, color);
        }
    }
}
