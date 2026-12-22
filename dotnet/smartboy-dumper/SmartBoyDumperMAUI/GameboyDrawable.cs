using Microsoft.Maui.Graphics;

namespace SmartBoyDumperMAUI
{
    // Zeichnet den aktuellen Gameboy-Frame auf den GraphicsView.
    public class GameboyDrawable : IDrawable
    {
        private Microsoft.Maui.Graphics.IImage? _image;

        public void SetImage(Microsoft.Maui.Graphics.IImage image)
        {
            _image?.Dispose();
            _image = image;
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
    }
}
