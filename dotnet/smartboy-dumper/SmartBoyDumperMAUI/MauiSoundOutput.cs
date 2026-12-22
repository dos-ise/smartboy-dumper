using System;
using System.Threading;
using Android.Media;
using CoreBoy;
using CoreBoy.sound;

namespace SmartBoyDumperMAUI
{
    public class MauiSoundOutput : ISoundOutput
    {
        private const int SampleRate = 44100;
        private const int BufferFrames = SampleRate / 20;
        private const int MaxQueuedFrames = SampleRate / 5;

        private readonly object _sync = new object();
        private readonly short[] _pcm = new short[MaxQueuedFrames * 2];
        private int _writePosition;
        private int _readPosition;
        private int _queuedFrames;
        private AudioTrack? _track;
        private Thread? _audioThread;
        private bool _stopping;
        private bool _failed;
        private int _batchStartPosition;
        private int _batchFrames;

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
                    _batchStartPosition = 0;
                    _batchFrames = 0;

                    var minBuffer = AudioTrack.GetMinBufferSize(SampleRate, ChannelOut.Stereo, Encoding.Pcm16bit);
                    if (minBuffer <= 0)
                    {
                        minBuffer = 4096;
                    }

                    var bufferBytes = Math.Max(minBuffer, 2048);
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
                _batchStartPosition = 0;
                _batchFrames = 0;
            }
        }

        public void Play(int left, int right)
        {
            lock (_sync)
            {
                if (_track == null || _stopping || _failed || _queuedFrames >= MaxQueuedFrames)
                {
                    return;
                }

                var sampleLeft = Math.Clamp((left - 128) * 256, short.MinValue, short.MaxValue);
                var sampleRight = Math.Clamp((right - 128) * 256, short.MinValue, short.MaxValue);
                _pcm[_writePosition] = (short)sampleLeft;
                _pcm[_writePosition + 1] = (short)sampleRight;
                _writePosition = (_writePosition + 2) % _pcm.Length;
                _queuedFrames++;
                Monitor.Pulse(_sync);
            }
        }

        private void AudioLoop()
        {
            var buffer = new short[BufferFrames * 2];
            while (true)
            {
                int count;
                lock (_sync)
                {
                    while (_queuedFrames == 0 && !_stopping)
                    {
                        Monitor.Wait(_sync, 20);
                    }

                    if (_queuedFrames == 0 && _stopping)
                    {
                        return;
                    }

                    if (_batchFrames > 0)
                    {
                        Monitor.Wait(_sync, 20);
                        continue;
                    }

                    count = Math.Min(buffer.Length / 2, _queuedFrames);
                    _batchStartPosition = _readPosition;
                    _batchFrames = count;
                    for (var i = 0; i < count; i++)
                    {
                        buffer[i * 2] = _pcm[_readPosition];
                        buffer[i * 2 + 1] = _pcm[_readPosition + 1];
                        _readPosition = (_readPosition + 2) % _pcm.Length;
                    }
                }

                try
                {
                    var track = _track;
                    if (track == null)
                    {
                        return;
                    }

                    int countToWrite;
                    lock (_sync)
                    {
                        countToWrite = _batchFrames * 2;
                    }

                    var written = track.Write(buffer, 0, countToWrite);

                    lock (_sync)
                    {
                        if (_failed || _stopping)
                        {
                            _batchFrames = 0;
                            Monitor.PulseAll(_sync);
                            return;
                        }

                        if (written <= 0)
                        {
                            throw new InvalidOperationException($"AudioTrack.Write failed: {written}");
                        }

                        var writtenFrames = written / 2;
                        _readPosition = (_batchStartPosition + writtenFrames * 2) % _pcm.Length;
                        _queuedFrames = Math.Max(0, _queuedFrames - writtenFrames);
                        _batchFrames = 0;
                        Monitor.PulseAll(_sync);
                    }
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Warn("SmartBoy", $"Audio thread error: {ex.Message}");
                    lock (_sync)
                    {
                        _failed = true;
                        _batchFrames = 0;
                        Monitor.PulseAll(_sync);
                    }
                }
            }
        }
    }
}
