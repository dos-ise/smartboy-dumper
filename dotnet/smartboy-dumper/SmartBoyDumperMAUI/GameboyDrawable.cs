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

        // Geometrie von Resources/Raw/gb_frame.png (549x482): der transparente
        // Bildschirm-Ausschnitt liegt bei x=141..406, y=117..356.
        private const float FrameWidth = 549f;
        private const float FrameHeight = 482f;
        private const float ScreenLeft = 141f;
        private const float ScreenTop = 117f;
        private const float ScreenWidth = 266f;
        private const float ScreenHeight = 240f;

        private readonly object _sync = new object();
        private readonly Bitmap?[] _bitmaps = new Bitmap?[BufferCount];
        private readonly PlatformImage?[] _images = new PlatformImage?[BufferCount];
        private Bitmap? _frameBitmap;
        private PlatformImage? _frameImage;
        private int _writeIndex;
        private int _readyIndex = -1;
        private int _drawIndex = -1;

        public void SetFrame(byte[] pngBytes)
        {
            var bitmap = BitmapFactory.DecodeByteArray(pngBytes, 0, pngBytes.Length);
            if (bitmap == null)
            {
                return;
            }

            var image = new PlatformImage(bitmap);
            lock (_sync)
            {
                _frameImage?.Dispose();
                _frameBitmap?.Dispose();
                _frameBitmap = bitmap;
                _frameImage = image;
            }
        }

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
                if (_frameImage == null)
                {
                    var scale = Math.Min(dirtyRect.Width / imgWidth, dirtyRect.Height / imgHeight);
                    var drawWidth = imgWidth * scale;
                    var drawHeight = imgHeight * scale;
                    var x = dirtyRect.Left + (dirtyRect.Width - drawWidth) / 2;
                    var y = dirtyRect.Top;

                    canvas.DrawImage(image, x, y, drawWidth, drawHeight);
                    return;
                }

                // Rahmen einpassen und das Spielfeld exakt in den transparenten
                // Ausschnitt des Rahmens zeichnen.
                var frameScale = Math.Min(dirtyRect.Width / FrameWidth, dirtyRect.Height / FrameHeight);
                var frameDrawWidth = FrameWidth * frameScale;
                var frameDrawHeight = FrameHeight * frameScale;
                var frameX = dirtyRect.Left + (dirtyRect.Width - frameDrawWidth) / 2;
                var frameY = dirtyRect.Top;

                canvas.DrawImage(_frameImage, frameX, frameY, frameDrawWidth, frameDrawHeight);
                canvas.DrawImage(image,
                    frameX + ScreenLeft * frameScale,
                    frameY + ScreenTop * frameScale,
                    ScreenWidth * frameScale,
                    ScreenHeight * frameScale);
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

                _frameImage?.Dispose();
                _frameImage = null;
                _frameBitmap?.Dispose();
                _frameBitmap = null;

                _writeIndex = 0;
                _readyIndex = -1;
                _drawIndex = -1;
            }
        }
    }
}
