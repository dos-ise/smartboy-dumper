using Android.Graphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using RectF = Microsoft.Maui.Graphics.RectF;

namespace SmartBoyDumperMAUI
{
    // Zeichnet den aktuellen Gameboy-Frame auf den GraphicsView.
    public class GameboyDrawable : IDrawable, IDisposable
    {
        private PlatformImage? _image;
        private Bitmap? _bitmap;

        public void SetPixels(int[] pixels)
        {
            if (_bitmap == null)
            {
                _bitmap = Bitmap.CreateBitmap(MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight, Bitmap.Config.Argb8888!);
                _image = new PlatformImage(_bitmap);
            }

            _bitmap.SetPixels(pixels, 0, MauiDisplay.DisplayWidth, 0, 0, MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight);
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            canvas.FillColor = Colors.Black;
            canvas.FillRectangle(dirtyRect);

            if (_image == null)
            {
                return;
            }

            var imgWidth = _image.Width;
            var imgHeight = _image.Height;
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

            canvas.DrawImage(_image, x, y, drawWidth, drawHeight);
        }

        public void Dispose()
        {
            _image?.Dispose();
            _image = null;
            _bitmap = null;
        }
    }
}
