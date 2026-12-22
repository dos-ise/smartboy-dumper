using Android.Graphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using RectF = Microsoft.Maui.Graphics.RectF;

namespace SmartBoyDumperMAUI
{
    // Zeichnet den aktuellen Gameboy-Frame auf den GraphicsView.
    public class GameboyDrawable : IDrawable, IDisposable
    {
        private const int BufferCount = 3;

        private readonly object _sync = new object();
        private readonly Bitmap?[] _bitmaps = new Bitmap?[BufferCount];
        private readonly PlatformImage?[] _images = new PlatformImage?[BufferCount];
        private int _writeIndex;
        private int _readyIndex = -1;
        private int _drawIndex = -1;

        public void SetPixels(int[] pixels)
        {
            lock (_sync)
            {
                // Never write into the buffer that the renderer may still be
                // reading from; overwriting a pending frame is harmless.
                if (_writeIndex == _drawIndex)
                {
                    _writeIndex = NextIndex(_writeIndex);
                }

                if (_bitmaps[_writeIndex] == null)
                {
                    for (var i = 0; i < BufferCount; i++)
                    {
                        if (_bitmaps[i] != null)
                        {
                            continue;
                        }

                        var bitmap = Bitmap.CreateBitmap(MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight,
                            Bitmap.Config.Argb8888!);
                        _bitmaps[i] = bitmap;
                        _images[i] = new PlatformImage(bitmap);
                    }
                }

                _bitmaps[_writeIndex]!.SetPixels(pixels, 0, MauiDisplay.DisplayWidth, 0, 0,
                    MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight);
                _readyIndex = _writeIndex;
                _writeIndex = NextIndex(_writeIndex);
            }
        }

        private static int NextIndex(int index)
        {
            index++;
            return index >= BufferCount ? 0 : index;
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            lock (_sync)
            {
                canvas.FillColor = Colors.Black;
                canvas.FillRectangle(dirtyRect);

                if (_readyIndex >= 0)
                {
                    _drawIndex = _readyIndex;
                    _readyIndex = -1;
                }

                if (_drawIndex < 0)
                {
                    return;
                }

                var image = _images[_drawIndex];
                if (image == null)
                {
                    return;
                }

                var imgWidth = image.Width;
                var imgHeight = image.Height;
                if (imgWidth <= 0 || imgHeight <= 0)
                {
                    return;
                }

                // AspectFit: das Bild füllt die verfügbare Breite so groß wie
                // möglich, ohne das Seitenverhältnis zu verzerren. Obenbündig,
                // damit oben kein Platz verschwendet wird.
                var scale = Math.Min(dirtyRect.Width / imgWidth, dirtyRect.Height / imgHeight);
                var drawWidth = imgWidth * scale;
                var drawHeight = imgHeight * scale;
                var x = dirtyRect.Left + (dirtyRect.Width - drawWidth) / 2;
                var y = dirtyRect.Top;

                canvas.DrawImage(image, x, y, drawWidth, drawHeight);
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                for (var i = 0; i < BufferCount; i++)
                {
                    _images[i]?.Dispose();
                    _images[i] = null;
                    _bitmaps[i]?.Dispose();
                    _bitmaps[i] = null;
                }

                _writeIndex = 0;
                _readyIndex = -1;
                _drawIndex = -1;
            }
        }
    }
}
