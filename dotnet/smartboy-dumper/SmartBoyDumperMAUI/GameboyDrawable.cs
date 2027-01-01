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

        // Referenzraster mit schmalem Rand, damit das Spielfenster fast die
        // volle obere Bildschirmhaelfte ausfuellt.
        private const float ReferenceWidth = 314f;
        private const float ReferenceTopHeight = 328f;

        private readonly object _sync = new object();
        private readonly Bitmap?[] _bitmaps = new Bitmap?[BufferCount];
        private readonly PlatformImage?[] _images = new PlatformImage?[BufferCount];
        private int _writeIndex;
        private int _readyIndex = -1;
        private int _drawIndex = -1;

        // Statisches Gehaeuse wird nur bei Groessenaenderung neu gerendert.
        private Bitmap? _chromeBitmap;
        private Canvas? _chromeCanvas;
        private int _chromeWidth = -1;
        private int _chromeHeight = -1;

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
                if (_readyIndex >= 0)
                {
                    _drawIndex = _readyIndex;
                    _readyIndex = -1;
                }

                var layout = ComputeLayout(dirtyRect);

                if (!DrawChrome(canvas, dirtyRect, layout))
                {
                    return;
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

                // Spielfeld so gross wie moeglich im LCD-Ausschnitt,
                // zentriert, ohne das Seitenverhaeltnis zu verzerren.
                var aperture = layout.Aperture;
                if (aperture.Width <= 0 || aperture.Height <= 0)
                {
                    return;
                }

                var imgWidth = image.Width;
                var imgHeight = image.Height;
                var scale = Math.Min(aperture.Width / imgWidth, aperture.Height / imgHeight);
                var drawWidth = imgWidth * scale;
                var drawHeight = imgHeight * scale;
                var x = aperture.Left + (aperture.Width - drawWidth) / 2f;
                var y = aperture.Top + (aperture.Height - drawHeight) / 2f;

                canvas.DrawImage(image, x, y, drawWidth, drawHeight);
            }
        }

        // Zeichnet das statische Gehaeuse in einen Bitmap-Cache und blittet es
        // in jedes Frame; nur die Groessenaenderung loest ein Neu-Rendern aus.
        private bool DrawChrome(ICanvas canvas, RectF dirtyRect, in Layout layout)
        {
            if (canvas is not PlatformCanvas platformCanvas || platformCanvas.Canvas == null)
            {
                canvas.Antialias = true;
                DrawCasing(canvas, dirtyRect, layout);
                DrawLens(canvas, layout);
                DrawLcdBacking(canvas, layout);
                DrawWordmark(canvas, layout);
                DrawSpeakerSlots(canvas, dirtyRect, layout);
                return true;
            }

            var density = platformCanvas.Canvas.Density;
            var pixelWidth = Math.Max(1, (int)MathF.Round(dirtyRect.Width * density));
            var pixelHeight = Math.Max(1, (int)MathF.Round(dirtyRect.Height * density));

            if (_chromeBitmap == null || _chromeWidth != pixelWidth || _chromeHeight != pixelHeight)
            {
                _chromeBitmap?.Dispose();
                _chromeCanvas?.Dispose();
                _chromeBitmap = Bitmap.CreateBitmap(pixelWidth, pixelHeight, Bitmap.Config.Argb8888!);
                _chromeCanvas = new Canvas(_chromeBitmap);
                _chromeWidth = pixelWidth;
                _chromeHeight = pixelHeight;

                using var renderCanvas = new PlatformCanvas(Android.App.Application.Context)
                {
                    Canvas = _chromeCanvas,
                    Antialias = true
                };
                renderCanvas.SaveState();
                renderCanvas.Scale(pixelWidth / dirtyRect.Width, pixelHeight / dirtyRect.Height);
                DrawCasing(renderCanvas, dirtyRect, layout);
                DrawLens(renderCanvas, layout);
                DrawLcdBacking(renderCanvas, layout);
                DrawWordmark(renderCanvas, layout);
                DrawSpeakerSlots(renderCanvas, dirtyRect, layout);
                renderCanvas.RestoreState();
            }

            platformCanvas.Canvas.DrawBitmap(_chromeBitmap, dirtyRect.Left * density, dirtyRect.Top * density, null);
            return true;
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

        // Referenzkoordinaten: 314x328 Einheiten. Die obere Haelfte
        // (Linse + Schriftzug) wird in die obere sichtbare Bildschirmhaelfte
        // skaliert, das Gehaeuse fuellt den Rest.
        private static Layout ComputeLayout(RectF dirtyRect)
        {
            if (dirtyRect.Width <= 0 || dirtyRect.Height <= 0)
            {
                return new Layout(0f, dirtyRect.Left, dirtyRect.Top, default, default);
            }

            var scale = Math.Min(dirtyRect.Width / ReferenceWidth, dirtyRect.Height * 0.5f / ReferenceTopHeight);
            var offsetX = dirtyRect.Left + (dirtyRect.Width - ReferenceWidth * scale) / 2f;
            var offsetY = dirtyRect.Top;

            // Linse: dunkler Rahmen mit schmalem Rand, damit das LCD gross bleibt.
            var lens = new RectF(
                offsetX + 6f * scale,
                offsetY + 12f * scale,
                302f * scale,
                278f * scale);

            // LCD-Fenster (160x144) nimmt den Grossteil der Linse ein.
            var aperture = new RectF(
                offsetX + 24f * scale,
                offsetY + 40f * scale,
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
            canvas.FillRectangle(dirtyRect.Left, dirtyRect.Top, dirtyRect.Width, layout.Y(12f) - dirtyRect.Top);

            canvas.StrokeColor = CaseGrooveColor;
            canvas.StrokeSize = Math.Max(1f, 1.4f * s);
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(layout.X(10f), layout.Y(5f), layout.X(ReferenceWidth - 10f), layout.Y(5f));
            canvas.DrawLine(layout.X(14f), layout.Y(9f), layout.X(ReferenceWidth - 14f), layout.Y(9f));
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
            canvas.DrawLine(lens.Left + 12f * s, lens.Top + 4f * s, lens.Right - 12f * s, lens.Top + 4f * s);

            canvas.StrokeColor = LensShadowColor;
            canvas.StrokeSize = Math.Max(1f, 2f * s);
            canvas.DrawRoundedRectangle(lens.X, lens.Y, lens.Width, lens.Height, radius);

            // Magenta-/Blaustreifen und "DOT MATRIX WITH STEREO SOUND".
            var stripeLeft = lens.Left + 14f * s;
            var stripeRight = lens.Right - 14f * s;
            var center = lens.Center.X;
            var gapLeft = center - 62f * s;
            var gapRight = center + 62f * s;

            canvas.FillColor = StripeMagentaColor;
            canvas.FillRectangle(stripeLeft, lens.Top + 8f * s, gapLeft - stripeLeft, 3.5f * s);
            canvas.FillRectangle(gapRight, lens.Top + 8f * s, stripeRight - gapRight, 3.5f * s);

            canvas.FillColor = StripeBlueColor;
            canvas.FillRectangle(stripeLeft, lens.Top + 14.5f * s, gapLeft - stripeLeft, 4f * s);
            canvas.FillRectangle(gapRight, lens.Top + 14.5f * s, stripeRight - gapRight, 4f * s);

            canvas.Font = LabelFont;
            canvas.FontSize = 6f * s;
            canvas.FontColor = LensTextColor;
            canvas.DrawString("DOT MATRIX WITH STEREO SOUND", center, lens.Top + 16f * s, HorizontalAlignment.Center);

            // Rote Batterie-LED links in der Linse.
            var ledX = lens.Left + 4f * s;
            var ledY = lens.Top + 96f * s;
            var ledSize = 8f * s;

            canvas.FillColor = LensShadowColor;
            canvas.FillEllipse(ledX - 1.5f * s, ledY - 1.5f * s, ledSize + 3f * s, ledSize + 3f * s);
            canvas.FillColor = LedColor;
            canvas.FillEllipse(ledX, ledY, ledSize, ledSize);
            canvas.FillColor = LedHighlightColor;
            canvas.FillEllipse(ledX + 1.5f * s, ledY + 1.2f * s, 3f * s, 2.4f * s);

            canvas.Font = LabelFont;
            canvas.FontSize = 3.4f * s;
            canvas.FontColor = LensTextColor;
            canvas.DrawString("BATTERY", ledX + ledSize / 2f, ledY + ledSize + 8f * s, HorizontalAlignment.Center);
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
            var x = layout.X(20f);
            var y = layout.Y(326f);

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
                _chromeCanvas?.Dispose();
                _chromeCanvas = null;
                _chromeBitmap?.Dispose();
                _chromeBitmap = null;
                _chromeWidth = -1;
                _chromeHeight = -1;
            }
        }
    }
}
