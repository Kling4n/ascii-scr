// A sound made while it plays: a thread of its own fills a few short buffers in
// turn, in stereo at 44.1 kHz, and hands them to waveOut, with the volume faded
// smoothly. An animation keeps one for the whole process, however many screens
// show it, as the reef does its music.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiSS
{
    public abstract class SoundStream
    {
        public const int Rate = 44100;

        readonly object gate = new object();
        readonly string name;
        Thread thread;
        volatile bool stop;
        volatile bool sounding;
        bool playing;
        // the volume: where it is, where it is going and how far it moves per frame
        float gain, target, step;
        float wantVolume = -1, wantFade;

        protected SoundStream(string name)
        {
            this.name = name;
        }

        /// <summary>Starts it if it is not playing, and fades to <paramref name="volume"/> over <paramref name="fade"/> seconds.</summary>
        public void Start(float volume, float fade)
        {
            lock (gate)
            {
                Fade(volume, fade);
                if (playing) return;
                playing = true;
                stop = false;
                thread = new Thread(Run) { IsBackground = true, Name = name };
                thread.Start();
            }
        }

        /// <summary>Fades out over <paramref name="seconds"/> and returns when it is quiet.</summary>
        public void Stop(float seconds)
        {
            Thread t;
            lock (gate)
            {
                if (!playing) return;
                Fade(0, seconds);
                t = thread;
            }
            // the fade, and the buffers already queued after it began
            if (sounding) Thread.Sleep(TimeSpan.FromSeconds(seconds + 0.25));
            stop = true;
            t?.Join(1000);
            lock (gate)
            {
                playing = false;
                sounding = false;
            }
        }

        void Fade(float to, float seconds)
        {
            lock (gate)
            {
                wantVolume = Math.Min(Math.Max(to, 0), 1);
                wantFade = seconds;
            }
        }

        /// <summary>Makes the next <paramref name="frames"/> frames: left and right in turn, about -1...1.</summary>
        protected abstract void Render(float[] lr, int frames);

        void Run()
        {
            var format = new WaveOut.WAVEFORMATEX
            {
                wFormatTag = 1, nChannels = 2, nSamplesPerSec = Rate,
                wBitsPerSample = 16, nBlockAlign = 4, nAvgBytesPerSec = Rate * 4,
            };
            var ready = new AutoResetEvent(false);
            int err = WaveOut.waveOutOpen(out IntPtr hwo, WaveOut.WAVE_MAPPER, ref format, ready.SafeWaitHandle.DangerousGetHandle(),
                                          IntPtr.Zero, WaveOut.CALLBACK_EVENT);
            if (err != 0)
            {
                Log.Write(name + ": waveOutOpen failed, " + err);
                lock (gate) playing = false;
                ready.Dispose();
                return;
            }

            const int count = 4;
            int frames = Rate / 20;
            int hdrSize = Marshal.SizeOf(typeof(WaveOut.WAVEHDR));
            int flagsAt = (int)Marshal.OffsetOf(typeof(WaveOut.WAVEHDR), "dwFlags");
            var headers = new IntPtr[count];
            var buffers = new IntPtr[count];
            var mix = new float[frames * 2];
            var block = new short[frames * 2];
            var queued = new bool[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    buffers[i] = Marshal.AllocHGlobal(block.Length * 2);
                    headers[i] = Marshal.AllocHGlobal(hdrSize);
                    var hdr = new WaveOut.WAVEHDR { lpData = buffers[i], dwBufferLength = (uint)(block.Length * 2) };
                    Marshal.StructureToPtr(hdr, headers[i], false);
                    WaveOut.waveOutPrepareHeader(hwo, headers[i], hdrSize);
                }
                sounding = true;
                while (!stop)
                {
                    for (int i = 0; i < count && !stop; i++)
                    {
                        int flags = Marshal.ReadInt32(headers[i], flagsAt);
                        if (queued[i] && (flags & WaveOut.WHDR_DONE) == 0) continue;
                        Fill(mix, block, frames);
                        Marshal.Copy(block, 0, buffers[i], block.Length);
                        WaveOut.waveOutWrite(hwo, headers[i], hdrSize);
                        queued[i] = true;
                    }
                    ready.WaitOne(30);
                }
            }
            catch (Exception e)
            {
                Log.Write(name + ": " + e.Message);
            }
            finally
            {
                WaveOut.waveOutReset(hwo);
                for (int i = 0; i < count; i++)
                {
                    if (headers[i] != IntPtr.Zero)
                    {
                        WaveOut.waveOutUnprepareHeader(hwo, headers[i], hdrSize);
                        Marshal.FreeHGlobal(headers[i]);
                    }
                    if (buffers[i] != IntPtr.Zero) Marshal.FreeHGlobal(buffers[i]);
                }
                WaveOut.waveOutClose(hwo);
                ready.Dispose();
            }
        }

        void Fill(float[] mix, short[] block, int frames)
        {
            float g, t, st;
            lock (gate)
            {
                if (wantVolume >= 0)
                {
                    target = wantVolume;
                    float span = Math.Abs(target - gain);
                    step = wantFade <= 0 ? 1 : span / (wantFade * Rate);
                    wantVolume = -1;
                }
                g = gain;
                t = target;
                st = step;
            }
            Render(mix, frames);
            for (int f = 0; f < frames; f++)
            {
                if (g < t) g = Math.Min(g + st, t);
                else if (g > t) g = Math.Max(g - st, t);
                for (int c = 0; c < 2; c++)
                {
                    float v = mix[f * 2 + c] * g;
                    // round off the loudest peaks rather than clip them
                    if (v > 0.8f) v = 0.8f + 0.2f * (float)Math.Tanh((v - 0.8f) * 5);
                    else if (v < -0.8f) v = -0.8f - 0.2f * (float)Math.Tanh((-v - 0.8f) * 5);
                    block[f * 2 + c] = (short)(v * 32767);
                }
            }
            lock (gate) gain = g;
        }
    }
}
