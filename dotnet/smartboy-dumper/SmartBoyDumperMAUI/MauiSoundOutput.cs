using System;
using System.Threading;
using Android.Media;
using CoreBoy.sound;

namespace SmartBoyDumperMAUI
{
    public class MauiSoundOutput : ISoundOutput, CoreBoy.ISaveStateSoundOutput
    {
        private const int SampleRate = 44100;
        private const int MaxQueuedFrames = 8192;
        private const int PcmMask = MaxQueuedFrames * 2 - 1;
        private const int BatchFrames = 512;
        private const int AudioBufferBytes = 16384;
        private const double VolumeScale = 60.0;
        private static readonly double DcPole = Math.Exp(-2.0 * Math.PI * 28.0 / SampleRate);

        private readonly object _sync = new object();
        private readonly short[] _pcm = new short[MaxQueuedFrames * 2];
        private int _writePosition;
        private int _readPosition;
        private int _queuedFrames;
        private AudioTrack? _track;
        private Thread? _audioThread;
        private volatile bool _stopping;
        private volatile bool _failed;
        private double _leftPrevInput;
        private double _leftPrevOutput;
        private double _rightPrevInput;
        private double _rightPrevOutput;

        public void Start()
        {
            lock (_sync)
            {
                if (_track != null)
                {
                    return;
                }

                try
                {
                    _writePosition = 0;
                    _readPosition = 0;
                    _queuedFrames = 0;
                    _stopping = false;
                    _failed = false;
                    _leftPrevInput = 0;
                    _leftPrevOutput = 0;
                    _rightPrevInput = 0;
                    _rightPrevOutput = 0;

                    var minBuffer = AudioTrack.GetMinBufferSize(SampleRate, ChannelOut.Stereo, Encoding.Pcm16bit);
                    if (minBuffer <= 0)
                    {
                        minBuffer = AudioBufferBytes;
                    }

                    var bufferBytes = Math.Max(minBuffer, AudioBufferBytes);
                    _track = new AudioTrack(Android.Media.Stream.Music, SampleRate, ChannelConfiguration.Stereo,
                        Encoding.Pcm16bit, bufferBytes, AudioTrackMode.Stream);
                    _track.Play();
                    _audioThread = new Thread(AudioLoop) { IsBackground = true, Name = "SmartBoyAudio" };
                    _audioThread.Start();
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Warn("SmartBoy", $"Audio start failed: {ex.Message}");
                    _track?.Release();
                    _track = null;
                    _audioThread = null;
                }
            }
        }

        public void Stop()
        {
            Thread? thread;
            AudioTrack? track;
            lock (_sync)
            {
                track = _track;
                if (track == null)
                {
                    return;
                }

                _stopping = true;
                thread = _audioThread;
                Monitor.PulseAll(_sync);
            }

            if (thread != null && thread != Thread.CurrentThread)
            {
                thread.Join(2000);
            }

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

            lock (_sync)
            {
                _track = null;
                _audioThread = null;
                _writePosition = 0;
                _readPosition = 0;
                _queuedFrames = 0;
                _stopping = false;
            }
        }

        public void Play(int left, int right)
        {
            if (_track == null || _stopping || _failed)
            {
                return;
            }

            var scaledLeft = left * VolumeScale;
            var blockedLeft = scaledLeft - _leftPrevInput + DcPole * _leftPrevOutput;
            _leftPrevInput = scaledLeft;
            _leftPrevOutput = blockedLeft;

            var scaledRight = right * VolumeScale;
            var blockedRight = scaledRight - _rightPrevInput + DcPole * _rightPrevOutput;
            _rightPrevInput = scaledRight;
            _rightPrevOutput = blockedRight;

            var sampleLeft = (short)Math.Clamp((int)Math.Round(blockedLeft), short.MinValue, short.MaxValue);
            var sampleRight = (short)Math.Clamp((int)Math.Round(blockedRight), short.MinValue, short.MaxValue);

            lock (_sync)
            {
                if (_track == null || _stopping || _failed || _queuedFrames >= MaxQueuedFrames)
                {
                    return;
                }

                _pcm[_writePosition] = sampleLeft;
                _pcm[_writePosition + 1] = sampleRight;
                _writePosition = (_writePosition + 2) & PcmMask;
                _queuedFrames++;
                if (_queuedFrames == BatchFrames)
                {
                    Monitor.Pulse(_sync);
                }
            }
        }

        public void Reset()
        {
            lock (_sync)
            {
                _writePosition = 0;
                _readPosition = 0;
                _queuedFrames = 0;
                _leftPrevInput = 0;
                _leftPrevOutput = 0;
                _rightPrevInput = 0;
                _rightPrevOutput = 0;
                Array.Clear(_pcm, 0, _pcm.Length);
                Monitor.PulseAll(_sync);
            }
        }

        private void AudioLoop()
        {
            var buffer = new short[BatchFrames * 2];
            while (true)
            {
                int count;
                lock (_sync)
                {
                    while (_queuedFrames < BatchFrames && !_stopping)
                    {
                        Monitor.Wait(_sync, 5);
                    }

                    if (_queuedFrames == 0 && _stopping)
                    {
                        return;
                    }

                    count = Math.Min(BatchFrames, _queuedFrames);
                    for (var i = 0; i < count; i++)
                    {
                        buffer[i * 2] = _pcm[_readPosition];
                        buffer[i * 2 + 1] = _pcm[_readPosition + 1];
                        _readPosition = (_readPosition + 2) & PcmMask;
                    }

                    _queuedFrames -= count;
                }

                var track = _track;
                if (track == null)
                {
                    return;
                }

                try
                {
                    var written = track.Write(buffer, 0, count * 2);
                    if (written <= 0)
                    {
                        throw new InvalidOperationException($"AudioTrack.Write failed: {written}");
                    }

                    if (written < count * 2)
                    {
                        var remainingFrames = count - written / 2;
                        lock (_sync)
                        {
                            var rewind = (_readPosition - remainingFrames * 2) & PcmMask;
                            _readPosition = rewind;
                            _queuedFrames = Math.Min(MaxQueuedFrames, _queuedFrames + remainingFrames);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Warn("SmartBoy", $"Audio thread error: {ex.Message}");
                    _failed = true;
                    return;
                }
            }
        }
    }
}
