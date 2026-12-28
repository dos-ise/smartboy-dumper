using System;
using System.Linq;
using System.Threading;
using CoreBoy.gpu;
using CoreBoy.gui;

namespace SmartBoyDumperMAUI
{
    // Sammelt die von CoreBoy erzeugten Pixel und übergibt pro Frame einen
    // opaken ARGB-Pixelpuffer an die UI.
    public class MauiDisplay : IDisplay
    {
        public static readonly int DisplayWidth = 160;
        public static readonly int DisplayHeight = 144;

        public static readonly int[] Colors = { 0xe6f8da, 0x99c886, 0x437969, 0x051f2a };

        private int[] _rgb;
        private int[] _publishedFrame;
        private readonly object _lockObject = new object();
        private bool _doRefresh;
        private bool _frameInUse;
        private int _i;

        public bool Enabled { get; set; }
        public event FrameProducedEventHandler? OnFrameProduced;

        public MauiDisplay()
        {
            _rgb = new int[DisplayWidth * DisplayHeight];
            _publishedFrame = new int[DisplayWidth * DisplayHeight];
        }

        public void PutDmgPixel(int color)
        {
            if (_i < _rgb.Length)
            {
                _rgb[_i++] = Colors[color] | unchecked((int)0xff000000);
            }
        }

        public void PutColorPixel(int gbcRgb)
        {
            if (_i < _rgb.Length)
            {
                _rgb[_i++] = TranslateGbcRgb(gbcRgb) | unchecked((int)0xff000000);
            }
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
            Enabled = true;

            while (!token.IsCancellationRequested)
            {
                lock (_lockObject)
                {
                    while (!_doRefresh && !token.IsCancellationRequested)
                    {
                        Monitor.Wait(_lockObject, 100);
                    }

                    if (token.IsCancellationRequested)
                    {
                        break;
                    }
                }

                if (!RefreshScreen(token))
                {
                    break;
                }

                lock (_lockObject)
                {
                    _doRefresh = false;
                    Monitor.PulseAll(_lockObject);
                }
            }

            // Ensure the emulator thread is not left blocked in WaitForRefresh.
            lock (_lockObject)
            {
                _doRefresh = false;
                Monitor.PulseAll(_lockObject);
            }
        }

        private bool RefreshScreen(CancellationToken token)
        {
            int[] frame;
            lock (_lockObject)
            {
                while (_frameInUse && !token.IsCancellationRequested)
                {
                    Monitor.Wait(_lockObject, 100);
                }

                if (token.IsCancellationRequested)
                {
                    return false;
                }

                frame = _rgb;
                _rgb = _publishedFrame;
                _publishedFrame = frame;
                _frameInUse = true;
                _i = 0;
            }

            var handler = OnFrameProduced;
            if (handler == null)
            {
                ReleaseFrame(frame);
            }
            else
            {
                handler(this, frame);
            }

            return true;
        }

        public bool TrySnapshotFrame(out int[] frame)
        {
            lock (_lockObject)
            {
                if (_publishedFrame.All(pixel => pixel == 0))
                {
                    frame = Array.Empty<int>();
                    return false;
                }

                frame = (int[])_publishedFrame.Clone();
                return true;
            }
        }

        public void ReleaseFrame(int[] frame)
        {
            lock (_lockObject)
            {
                if (ReferenceEquals(frame, _publishedFrame))
                {
                    _frameInUse = false;
                }

                Monitor.PulseAll(_lockObject);
            }
        }
    }
}
