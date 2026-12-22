using Android.Graphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Color = Microsoft.Maui.Graphics.Color;
using RectF = Microsoft.Maui.Graphics.RectF;

namespace SmartBoyDumperMAUI
{
    // Zeichnet den aktuellen Gameboy-Frame auf den GraphicsView.
    public class GameboyDrawable : IDrawable, IDisposable
    {
        private const int BufferCount = 3;

        // Case-Farbe (wie im Tizen-Emulator), damit Letterboxing unsichtbar ist.
        private static readonly Color CaseColor = Color.FromArgb("#C0C0C0");
        // Dunkler Rand um das LCD, aehnlich dem .screen-border im Tizen-Design.
        private static readonly Color BezelColor = Color.FromArgb("#505050");
        private static readonly Color BezelShadowColor = Color.FromArgb("#3A3A3A");

        // Abstand des Bezel-Rahmens zum Spielfeld und zum Bildschirmrand.
        private const float BezelPadding = 20f;
        private const float CaseMargin = 8f;
        private const float BezelRadius = 14f;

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
                canvas.FillColor = CaseColor;
                canvas.FillRectangle(dirtyRect);

                if (_readyIndex >= 0)
                {
                    _drawIndex = _readyIndex;
                    _readyIndex = -1;
                }

                // Auch ohne fertigen Frame den abstrakten Rahmen zeichnen, damit
                // der Bildschirm nicht kurz als graue Flaeche erscheint.
                DrawFrame(canvas, dirtyRect);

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

                // Spielfeld so gross wie moeglich innerhalb des Bezel-Rahmens,
                // zentriert, ohne das Seitenverhaeltnis zu verzerren.
                var inset = (CaseMargin + BezelPadding) * 2f;
                var screenW = dirtyRect.Width - inset;
                var screenH = dirtyRect.Height - inset;
                if (screenW <= 0 || screenH <= 0)
                {
                    return;
                }

                var scale = Math.Min(screenW / imgWidth, screenH / imgHeight);
                var drawWidth = imgWidth * scale;
                var drawHeight = imgHeight * scale;
                var x = dirtyRect.Left + (dirtyRect.Width - drawWidth) / 2f;
                var y = dirtyRect.Top + (dirtyRect.Height - drawHeight) / 2f;

                canvas.DrawImage(image, x, y, drawWidth, drawHeight);
            }
        }

        // Abstrakter, duenner Game-Boy-Rahmen (an das Tizen-Design angelehnt):
        // dunkles Bezel mit abgerundeten Ecken und leichtem Schatten.
        private static void DrawFrame(ICanvas canvas, RectF dirtyRect)
        {
            var bezel = new RectF(
                dirtyRect.Left + CaseMargin,
                dirtyRect.Top + CaseMargin,
                dirtyRect.Width - CaseMargin * 2f,
                dirtyRect.Height - CaseMargin * 2f);

            if (bezel.Width <= BezelPadding * 2f || bezel.Height <= BezelPadding * 2f)
            {
                return;
            }

            // Schatten (nach unten rechts versetzt)
            canvas.FillColor = BezelShadowColor;
            canvas.FillRoundedRectangle(
                new RectF(bezel.X + 3f, bezel.Y + 3f, bezel.Width, bezel.Height),
                BezelRadius, BezelRadius);

            canvas.FillColor = BezelColor;
            canvas.FillRoundedRectangle(bezel, BezelRadius, BezelRadius);

            // Innenkante leicht abdunkeln (Bezel-Vertiefung)
            var inner = new RectF(
                bezel.X + 4f,
                bezel.Y + 4f,
                bezel.Width - 8f,
                bezel.Height - 8f);
            canvas.StrokeColor = BezelShadowColor;
            canvas.StrokeSize = 2f;
            canvas.DrawRoundedRectangle(inner, BezelRadius - 2f, BezelRadius - 2f);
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
