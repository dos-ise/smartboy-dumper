using System;
using System.Collections.Concurrent;
using System.Threading;
using Android.Media;
using CoreBoy;
using CoreBoy.sound;

namespace SmartBoyDumperMAUI
{
    // Gibt das vom CoreBoy erzeugte Audio (4.19 MHz) heruntergemischt auf
    // 44.1 kHz Stereo über Android AudioTrack aus.
    public class MauiSoundOutput : ISoundOutput
    {
        private const int SampleRate = 44100;
        private static readonly double DownsampleRatio = (double)Gameboy.TicksPerSec / SampleRate;
        // ~200ms Puffer: groß genug, um die Burst-Produktion des Emulators
        // (gekoppelt an den 60-FPS-Display-Refresh) abzufedern.
        private const int MaxBufferedFrames = SampleRate / 5;
        // AudioTrack-interner Puffer ebenfalls ~200ms (1 Frame = 4 Bytes).
        private const int AudioTrackBufferFrames = SampleRate / 5;

        private BlockingCollection<short[]>? _frames;
        private AudioTrack? _track;
        private Thread? _audioThread;
        private double _accumulator;
        private int _leftSum, _rightSum, _count;

        public void Start()
        {
            if (_track != null)
            {
                return;
            }

            try
            {
                var frames = new BlockingCollection<short[]>(MaxBufferedFrames);
                _frames = frames;

                var minBuffer = AudioTrack.GetMinBufferSize(SampleRate, ChannelOut.Stereo, Encoding.Pcm16bit);
                if (minBuffer <= 0)
                {
                    minBuffer = 4096;
                }

                var bufferBytes = Math.Max(minBuffer, AudioTrackBufferFrames * 4);

                _track = new AudioTrack(Android.Media.Stream.Music, SampleRate, ChannelConfiguration.Stereo, Encoding.Pcm16bit, bufferBytes, AudioTrackMode.Stream);
                _track.Play();

                _audioThread = new Thread(() => AudioLoop(frames)) { IsBackground = true, Name = "SmartBoyAudio" };
                _audioThread.Start();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("SmartBoy", $"Audio start failed: {ex.Message}");
                _track = null;
                _frames = null;
            }
        }

        public void Stop()
        {
            var track = _track;
            if (track == null)
            {
                return;
            }

            try
            {
                _frames?.CompleteAdding();
            }
            catch
            {
            }

            var thread = _audioThread;
            _audioThread = null;
            thread?.Join(2000);

            try
            {
                track.Stop();
            }
            catch
            {
            }

            try
            {
                track.Release();
            }
            catch
            {
            }

            _track = null;
            _frames = null;
        }

        public void Play(int left, int right)
        {
            _leftSum += left;
            _rightSum += right;
            _count++;
            _accumulator += 1.0;

            if (_accumulator >= DownsampleRatio)
            {
                _accumulator -= DownsampleRatio;
                var avgLeft = (double)_leftSum / _count;
                var avgRight = (double)_rightSum / _count;
                _leftSum = 0;
                _rightSum = 0;
                _count = 0;

                var outLeft = (short)((avgLeft - 128) * 256);
                var outRight = (short)((avgRight - 128) * 256);

                try
                {
                    _frames?.TryAdd(new[] { outLeft, outRight });
                }
                catch
                {
                    // Puffer bereits beendet - Samples verwerfen.
                }
            }
        }

        private void AudioLoop(BlockingCollection<short[]> frames)
        {
            // Kleine Batches (256 Frames) plus sofortiges Flushen von
            // Teilbatches, wenn der Emulator gerade keine Frames liefert
            // (er ist an den Display-Refresh gekoppelt und produziert in
            // Bursts). Ohne das Flushen würde der AudioTrack unterlaufen.
            var buffer = new short[512];
            var n = 0;
            try
            {
                while (true)
                {
                    if (frames.TryTake(out var frame, 20))
                    {
                        buffer[n++] = frame[0];
                        buffer[n++] = frame[1];
                        if (n >= buffer.Length)
                        {
                            _track?.Write(buffer, 0, n);
                            n = 0;
                        }
                    }
                    else
                    {
                        if (n > 0)
                        {
                            _track?.Write(buffer, 0, n);
                            n = 0;
                        }

                        if (frames.IsCompleted)
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("SmartBoy", $"Audio thread error: {ex.Message}");
            }
        }
    }
}
