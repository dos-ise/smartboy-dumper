using System.Threading;
using CoreBoy.gpu;
using CoreBoy.gui;

namespace SmartBoyDumperMAUI
{
    // Sammelt die von CoreBoy erzeugten Pixel und liefert pro Frame ein
    // 24-Bit-BMP über das OnFrameProduced-Event an die UI.
    public class MauiDisplay : IDisplay
    {
        public static readonly int DisplayWidth = 160;
        public static readonly int DisplayHeight = 144;

        public static readonly int[] Colors = { 0xe6f8da, 0x99c886, 0x437969, 0x051f2a };

        private readonly int[] _rgb;
        private readonly object _lockObject = new object();
        private bool _doRefresh;
        private int _i;

        public bool Enabled { get; set; }
        public event FrameProducedEventHandler? OnFrameProduced;

        public MauiDisplay()
        {
            _rgb = new int[DisplayWidth * DisplayHeight];
        }

        public void PutDmgPixel(int color)
        {
            _rgb[_i++] = Colors[color];
            _i = _i % _rgb.Length;
        }

        public void PutColorPixel(int gbcRgb)
        {
            _rgb[_i++] = TranslateGbcRgb(gbcRgb);
        }

        public static int TranslateGbcRgb(int gbcRgb)
        {
            var r = (gbcRgb >> 0) & 0x1f;
            var g = (gbcRgb >> 5) & 0x1f;
            var b = (gbcRgb >> 10) & 0x1f;
            var result = (r * 8) << 16;
            result |= (g * 8) << 8;
            result |= (b * 8) << 0;
            return result;
        }

        public void RequestRefresh()
        {
            lock (_lockObject)
            {
                _doRefresh = true;
                Monitor.Pulse(_lockObject);
            }
        }

        public void WaitForRefresh()
        {
            lock (_lockObject)
            {
                while (_doRefresh)
                {
                    Monitor.Wait(_lockObject);
                }
            }
        }

        public void Run(CancellationToken token)
        {
            lock (_lockObject)
            {
                _doRefresh = false;
            }

            Enabled = true;

            while (!token.IsCancellationRequested)
            {
                lock (_lockObject)
                {
                    while (!_doRefresh && !token.IsCancellationRequested)
                    {
                        Monitor.Wait(_lockObject, 100);
                    }

                    if (!_doRefresh)
                    {
                        break;
                    }
                }

                RefreshScreen();

                lock (_lockObject)
                {
                    _doRefresh = false;
                    Monitor.Pulse(_lockObject);
                }
            }

            // Ensure the emulator thread is not left blocked in WaitForRefresh.
            lock (_lockObject)
            {
                _doRefresh = false;
                Monitor.PulseAll(_lockObject);
            }
        }

        private void RefreshScreen()
        {
            var bytes = ToBmp(_rgb);
            OnFrameProduced?.Invoke(this, bytes);
            _i = 0;
        }

        // Erzeugt ein 24-Bit-BMP (unten nach oben, BGR) aus dem RGB-Array.
        private static byte[] ToBmp(int[] rgb)
        {
            var width = DisplayWidth;
            var height = DisplayHeight;
            var rowSize = (width * 3 + 3) & ~3;
            var dataSize = rowSize * height;
            var fileSize = 54 + dataSize;
            var bmp = new byte[fileSize];

            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            WriteInt32(bmp, 2, fileSize);
            WriteInt32(bmp, 10, 54);

            WriteInt32(bmp, 14, 40);
            WriteInt32(bmp, 18, width);
            WriteInt32(bmp, 22, height);
            WriteInt16(bmp, 26, 1);
            WriteInt16(bmp, 28, 24);
            WriteInt32(bmp, 30, 0);
            WriteInt32(bmp, 34, dataSize);
            WriteInt32(bmp, 38, 2835);
            WriteInt32(bmp, 42, 2835);
            WriteInt32(bmp, 46, 0);
            WriteInt32(bmp, 50, 0);

            var offset = 54;
            for (var y = height - 1; y >= 0; y--)
            {
                var rowStart = y * width;
                var rowOffset = offset;
                for (var x = 0; x < width; x++)
                {
                    var pixel = rgb[rowStart + x];
                    bmp[rowOffset++] = (byte)(pixel & 0xff);
                    bmp[rowOffset++] = (byte)((pixel >> 8) & 0xff);
                    bmp[rowOffset++] = (byte)((pixel >> 16) & 0xff);
                }

                offset += rowSize;
            }

            return bmp;
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value & 0xff);
            buffer[offset + 1] = (byte)((value >> 8) & 0xff);
            buffer[offset + 2] = (byte)((value >> 16) & 0xff);
            buffer[offset + 3] = (byte)((value >> 24) & 0xff);
        }

        private static void WriteInt16(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value & 0xff);
            buffer[offset + 1] = (byte)((value >> 8) & 0xff);
        }
    }
}
