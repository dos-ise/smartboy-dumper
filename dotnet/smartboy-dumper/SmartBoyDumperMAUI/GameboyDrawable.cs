using Android.Graphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Color = Microsoft.Maui.Graphics.Color;
using MauiFont = Microsoft.Maui.Graphics.Font;
using RectF = Microsoft.Maui.Graphics.RectF;

namespace SmartBoyDumperMAUI
{
    // Zeichnet den aktuellen Gameboy-Frame auf den GraphicsView.
    public class GameboyDrawable : IDrawable, IDisposable
    {
        private const int BufferCount = 3;

        // Farben und Proportionen des klassischen DMG-Gehaeuses.
        private static readonly Color CaseColor = Color.FromArgb("#C4C2BA");
        private static readonly Color CaseTopColor = Color.FromArgb("#CFCDC5");
        private static readonly Color CaseGrooveColor = Color.FromArgb("#A9A79F");
        private static readonly Color LensColor = Color.FromArgb("#52525E");
        private static readonly Color LensShadowColor = Color.FromArgb("#2C2C35");
        private static readonly Color LensHighlightColor = Color.FromArgb("#6A6A78");
        private static readonly Color StripeMagentaColor = Color.FromArgb("#8E1A5A");
        private static readonly Color StripeBlueColor = Color.FromArgb("#101868");
        private static readonly Color WordmarkColor = Color.FromArgb("#101868");
        private static readonly Color WordmarkShadowColor = Color.FromArgb("#0A0A3A");
        private static readonly Color LedColor = Color.FromArgb("#B02838");
        private static readonly Color LedHighlightColor = Color.FromArgb("#E05A68");
        private static readonly Color LcdBackingColor = Color.FromArgb("#0F1A0F");
        private static readonly Color LensTextColor = Color.FromArgb("#C8C8D8");
        private static readonly Color SpeakerSlotColor = Color.FromArgb("#96948C");
        private static readonly Color SpeakerSlotShadowColor = Color.FromArgb("#7E7C74");

        private static readonly MauiFont WordmarkFont = new MauiFont(string.Empty, 700, FontStyleType.Italic);
        private static readonly MauiFont LabelFont = new MauiFont(string.Empty, 700, FontStyleType.Normal);

        private const float ReferenceWidth = 506f;
        private const float ReferenceTopHeight = 430f;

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
                canvas.Antialias = true;

                if (_readyIndex >= 0)
                {
                    _drawIndex = _readyIndex;
                    _readyIndex = -1;
                }

                var layout = ComputeLayout(dirtyRect);

                // Gehaeuse, Linse, Beschriftung und Lautsprecher auch ohne
                // fertigen Frame zeichnen, damit kein leerer Screen aufblitzt.
                DrawCasing(canvas, dirtyRect, layout);
                DrawLens(canvas, layout);
                DrawLcdBacking(canvas, layout);
                DrawWordmark(canvas, layout);
                DrawSpeakerSlots(canvas, dirtyRect, layout);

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

                // Spielfeld so gross wie moeglich im LCD-Ausschnitt,
                // zentriert, ohne das Seitenverhaeltnis zu verzerren.
                var aperture = layout.Aperture;
                if (aperture.Width <= 0 || aperture.Height <= 0)
                {
                    return;
                }

                var scale = Math.Min(aperture.Width / imgWidth, aperture.Height / imgHeight);
                var drawWidth = imgWidth * scale;
                var drawHeight = imgHeight * scale;
                var x = aperture.Left + (aperture.Width - drawWidth) / 2f;
                var y = aperture.Top + (aperture.Height - drawHeight) / 2f;

                canvas.DrawImage(image, x, y, drawWidth, drawHeight);
            }
        }

        private readonly record struct Layout(
            float Scale,
            float OffsetX,
            float OffsetY,
            RectF Lens,
            RectF Aperture)
        {
            public float X(float referenceX) => OffsetX + referenceX * Scale;
            public float Y(float referenceY) => OffsetY + referenceY * Scale;
        }

        // Referenzkoordinaten: 506x448 Einheiten grosse DMG-Vorderansicht.
        // Die obere Haelfte (Linse + Schriftzug) wird in die obere
        // sichtbare Bildschirmhaelfte skaliert, das Gehaeuse fuellt den Rest.
        private static Layout ComputeLayout(RectF dirtyRect)
        {
            if (dirtyRect.Width <= 0 || dirtyRect.Height <= 0)
            {
                return new Layout(0f, dirtyRect.Left, dirtyRect.Top, default, default);
            }

            var scale = Math.Min(dirtyRect.Width / ReferenceWidth, dirtyRect.Height * 0.5f / ReferenceTopHeight);
            var offsetX = dirtyRect.Left + (dirtyRect.Width - ReferenceWidth * scale) / 2f;
            var offsetY = dirtyRect.Top;

            // Linse: klassische DMG-Position, horizontal zentriert.
            var lens = new RectF(
                offsetX + 38f * scale,
                offsetY + 65f * scale,
                429f * scale,
                322f * scale);

            // LCD-Fenster (160x144) sitzt in der Linse; darunter bleibt
            // Platz fuer das "Smartboy"-Logo.
            var aperture = new RectF(
                offsetX + 121f * scale,
                offsetY + 103f * scale,
                266f * scale,
                240f * scale);

            return new Layout(scale, offsetX, offsetY, lens, aperture);
        }

        private static void DrawCasing(ICanvas canvas, RectF dirtyRect, in Layout layout)
        {
            canvas.FillColor = CaseColor;
            canvas.FillRectangle(dirtyRect);

            if (layout.Scale <= 0f)
            {
                return;
            }

            var s = layout.Scale;

            // Leicht hellerer oberer Gehaeusebereich mit Zierlinien.
            canvas.FillColor = CaseTopColor;
            canvas.FillRectangle(dirtyRect.Left, dirtyRect.Top, dirtyRect.Width, layout.Y(18f) - dirtyRect.Top);

            canvas.StrokeColor = CaseGrooveColor;
            canvas.StrokeSize = Math.Max(1f, 1.4f * s);
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(layout.X(10f), layout.Y(18f), layout.X(ReferenceWidth - 10f), layout.Y(18f));
            canvas.DrawLine(layout.X(14f), layout.Y(24f), layout.X(ReferenceWidth - 14f), layout.Y(24f));
        }

        private static void DrawLens(ICanvas canvas, in Layout layout)
        {
            if (layout.Scale <= 0f)
            {
                return;
            }

            var s = layout.Scale;
            var lens = layout.Lens;
            var radius = 10f * s;

            // Schatten und dunkle Linse.
            canvas.FillColor = LensShadowColor;
            canvas.FillRoundedRectangle(lens.X + 2.5f * s, lens.Y + 3f * s, lens.Width, lens.Height, radius);

            canvas.FillColor = LensColor;
            canvas.FillRoundedRectangle(lens.X, lens.Y, lens.Width, lens.Height, radius);

            // Feine helle Oberkante und dunkle Umrandung.
            canvas.StrokeColor = LensHighlightColor;
            canvas.StrokeSize = Math.Max(1f, 1.4f * s);
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(lens.Left + 14f * s, lens.Top + 6f * s, lens.Right - 14f * s, lens.Top + 6f * s);

            canvas.StrokeColor = LensShadowColor;
            canvas.StrokeSize = Math.Max(1f, 2f * s);
            canvas.DrawRoundedRectangle(lens.X, lens.Y, lens.Width, lens.Height, radius);

            // Magenta-/Blaustreifen und "DOT MATRIX WITH STEREO SOUND".
            var stripeLeft = lens.Left + 20f * s;
            var stripeRight = lens.Right - 16f * s;
            var gapLeft = lens.Left + 135f * s;
            var gapRight = lens.Left + 361f * s;

            canvas.FillColor = StripeMagentaColor;
            canvas.FillRectangle(stripeLeft, lens.Top + 12f * s, gapLeft - stripeLeft, 4f * s);
            canvas.FillRectangle(gapRight, lens.Top + 12f * s, stripeRight - gapRight, 4f * s);

            canvas.FillColor = StripeBlueColor;
            canvas.FillRectangle(stripeLeft, lens.Top + 20f * s, gapLeft - stripeLeft, 5f * s);
            canvas.FillRectangle(gapRight, lens.Top + 20f * s, stripeRight - gapRight, 5f * s);

            canvas.Font = LabelFont;
            canvas.FontSize = 7.2f * s;
            canvas.FontColor = LensTextColor;
            canvas.DrawString("DOT MATRIX WITH STEREO SOUND", (gapLeft + gapRight) / 2f, lens.Top + 21.5f * s, HorizontalAlignment.Center);

            // Rote Batterie-LED links in der Linse.
            var ledX = lens.Left + 26f * s;
            var ledY = lens.Top + 114f * s;
            var ledSize = 13f * s;

            canvas.FillColor = LensShadowColor;
            canvas.FillEllipse(ledX - 2f * s, ledY - 2f * s, ledSize + 4f * s, ledSize + 4f * s);
            canvas.FillColor = LedColor;
            canvas.FillEllipse(ledX, ledY, ledSize, ledSize);
            canvas.FillColor = LedHighlightColor;
            canvas.FillEllipse(ledX + 2.5f * s, ledY + 2f * s, 4.5f * s, 3.6f * s);

            canvas.Font = LabelFont;
            canvas.FontSize = 5f * s;
            canvas.FontColor = LensTextColor;
            canvas.DrawString("BATTERY", ledX + ledSize / 2f, ledY + ledSize + 10f * s, HorizontalAlignment.Center);
        }

        private static void DrawLcdBacking(ICanvas canvas, in Layout layout)
        {
            if (layout.Scale <= 0f)
            {
                return;
            }

            var s = layout.Scale;
            var aperture = layout.Aperture;

            canvas.FillColor = LensShadowColor;
            canvas.FillRoundedRectangle(aperture.X - 3f * s, aperture.Y - 3f * s, aperture.Width + 6f * s, aperture.Height + 6f * s, 4f * s);
            canvas.FillColor = LcdBackingColor;
            canvas.FillRoundedRectangle(aperture.X, aperture.Y, aperture.Width, aperture.Height, 2f * s);
        }

        private static void DrawWordmark(ICanvas canvas, in Layout layout)
        {
            if (layout.Scale <= 0f)
            {
                return;
            }

            var s = layout.Scale;
            var fontSize = 30f * s;
            var x = layout.X(36f);
            var y = layout.Y(425f);

            canvas.Font = WordmarkFont;
            canvas.FontSize = fontSize;

            // Schatten und blauer Schriftzug wie beim GAME BOY-Logo.
            canvas.FontColor = WordmarkShadowColor;
            canvas.DrawString("Smartboy", x + 1.2f * s, y + 1.2f * s, HorizontalAlignment.Left);

            canvas.FontColor = WordmarkColor;
            canvas.DrawString("Smartboy", x, y, HorizontalAlignment.Left);
        }

        // Andeutung der Lautsprecher-Schlitze unten rechts: sechs schraege
        // Schlitze, leicht gedreht und dezent abgesetzt.
        private static void DrawSpeakerSlots(ICanvas canvas, RectF dirtyRect, in Layout layout)
        {
            var s = layout.Scale;
            if (s <= 0f)
            {
                return;
            }

            const int slotCount = 6;
            const float angle = 24f;
            var spacing = 10.5f * s;
            var slotLength = 46f * s;
            var slotThickness = 4.5f * s;
            var groupWidth = (slotCount - 1) * spacing + slotThickness;
            var radians = angle * MathF.PI / 180f;
            var boundsWidth = groupWidth * MathF.Cos(radians) + slotLength * MathF.Sin(radians);
            var boundsHeight = groupWidth * MathF.Sin(radians) + slotLength * MathF.Cos(radians);
            var marginRight = 26f * s;
            var marginBottom = 26f * s;
            var centerX = dirtyRect.Right - marginRight - boundsWidth / 2f;
            var centerY = dirtyRect.Bottom - marginBottom - boundsHeight / 2f;

            canvas.SaveState();
            canvas.Translate(centerX, centerY);
            canvas.Rotate(angle);

            for (var i = 0; i < slotCount; i++)
            {
                var x = -groupWidth / 2f + slotThickness / 2f + i * spacing;
                canvas.FillColor = SpeakerSlotShadowColor;
                canvas.FillRoundedRectangle(
                    x - slotThickness / 2f + 1.2f * s,
                    -slotLength / 2f + 1.2f * s,
                    slotThickness,
                    slotLength,
                    slotThickness / 2f);
                canvas.FillColor = SpeakerSlotColor;
                canvas.FillRoundedRectangle(
                    x - slotThickness / 2f,
                    -slotLength / 2f,
                    slotThickness,
                    slotLength,
                    slotThickness / 2f);
            }

            canvas.RestoreState();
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
