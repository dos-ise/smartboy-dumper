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

            if (_image != null)
            {
                canvas.DrawImage(_image, dirtyRect.Left, dirtyRect.Top, dirtyRect.Width, dirtyRect.Height);
            }
        }
    }
}
