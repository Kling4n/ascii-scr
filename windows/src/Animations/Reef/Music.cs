// The counterpart of Sources/AsciiReef/Music.swift: the ambient loop, one
// player for the whole process however many screens show the saver. The
// AAC file is decoded with Media Foundation and looped sample-exactly
// through waveOut, with the volume ramped in software.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiSS.Reef
{
    public sealed class Music : IMusic
    {
        public static readonly Music Shared = new Music();

        readonly object gate = new object();
        Thread thread;
        volatile bool stop;
        bool playing;
        // the volume: where it is, where it is going and how far it moves per frame
        float gain, target, step;
        float wantVolume = -1;
        float wantFade;

        /// <summary>Starts the loop (decoding it first, on a thread of its own) and fades it in.</summary>
        public void Start(float volume)
        {
            lock (gate)
            {
                Fade(volume, 4);
                if (playing) return;
                playing = true;
                stop = false;
                thread = new Thread(Run) { IsBackground = true, Name = "reef music" };
                thread.Start();
            }
        }

        public void SetVolume(float volume) => Fade(volume, 0.2f);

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
            if (sounding) Thread.Sleep(TimeSpan.FromSeconds(seconds + 0.45));
            stop = true;
            t?.Join(1000);
            lock (gate)
            {
                playing = false;
                sounding = false;
            }
        }

        volatile bool sounding;

        void Fade(float to, float seconds)
        {
            lock (gate)
            {
                wantVolume = Math.Min(Math.Max(to, 0), 1);
                wantFade = seconds;
            }
        }

        // MARK: decoding

        /// <summary>The loop as 16-bit PCM.</summary>
        sealed class Pcm
        {
            public short[] Samples;
            public int Channels, Rate;
            public long Frames => Samples.Length / Channels;
        }

        static string ExtractTrack()
        {
            string path = Path.Combine(Log.Folder, "ambient.m4a");
            using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("ambient.m4a"))
            {
                if (res == null) throw new FileNotFoundException("ambient.m4a is missing from the saver");
                var info = new FileInfo(path);
                if (!info.Exists || info.Length != res.Length)
                {
                    string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var f = File.Create(tmp)) res.CopyTo(f);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
            }
            return path;
        }

        static Pcm Decode(string path)
        {
            MF.MFStartup(MF.MF_VERSION, MF.MFSTARTUP_LITE);
            try
            {
                MF.MFCreateSourceReaderFromURL(path, IntPtr.Zero, out IMFSourceReader reader);
                try
                {
                    reader.SetStreamSelection(MF.ALL_STREAMS, false);
                    reader.SetStreamSelection(MF.FIRST_AUDIO_STREAM, true);
                    MF.MFCreateMediaType(out IMFMediaType want);
                    want.SetGUID(MF.MT_MAJOR_TYPE, MF.MediaType_Audio);
                    want.SetGUID(MF.MT_SUBTYPE, MF.AudioFormat_PCM);
                    want.SetUINT32(MF.MT_AUDIO_BITS_PER_SAMPLE, 16);
                    reader.SetCurrentMediaType(MF.FIRST_AUDIO_STREAM, IntPtr.Zero, want);
                    Marshal.ReleaseComObject(want);
                    reader.GetCurrentMediaType(MF.FIRST_AUDIO_STREAM, out IMFMediaType got);
                    got.GetUINT32(MF.MT_AUDIO_NUM_CHANNELS, out int channels);
                    got.GetUINT32(MF.MT_AUDIO_SAMPLES_PER_SECOND, out int rate);
                    got.GetUINT32(MF.MT_AUDIO_BITS_PER_SAMPLE, out int bits);
                    Marshal.ReleaseComObject(got);
                    if (bits != 16 || channels < 1 || rate < 8000) throw new Exception($"unexpected format {channels} ch {rate} Hz {bits} bit");

                    var chunks = new List<byte[]>();
                    long total = 0;
                    while (true)
                    {
                        reader.ReadSample(MF.FIRST_AUDIO_STREAM, 0, out _, out int flags, out _, out IMFSample sample);
                        if (sample != null)
                        {
                            sample.ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
                            buffer.Lock(out IntPtr data, out _, out int length);
                            var bytes = new byte[length];
                            Marshal.Copy(data, bytes, 0, length);
                            buffer.Unlock();
                            Marshal.ReleaseComObject(buffer);
                            Marshal.ReleaseComObject(sample);
                            chunks.Add(bytes);
                            total += length;
                        }
                        if ((flags & MF.SOURCE_READERF_ENDOFSTREAM) != 0 || (flags & MF.SOURCE_READERF_ERROR) != 0) break;
                    }
                    var samples = new short[total / 2];
                    long at = 0;
                    foreach (var c in chunks)
                    {
                        Buffer.BlockCopy(c, 0, samples, (int)at, c.Length);
                        at += c.Length;
                    }
                    return new Pcm { Samples = samples, Channels = channels, Rate = rate };
                }
                finally
                {
                    Marshal.ReleaseComObject(reader);
                }
            }
            finally
            {
                MF.MFShutdown();
            }
        }

        /// <summary>The loop is 192 seconds long and periodic. The encoder put a little silence in
        /// front of it and may have padded the end; take both off so that it joins without a seam.</summary>
        static void Trim(Pcm pcm)
        {
            long exact = 192L * pcm.Rate;
            long extra = pcm.Frames - exact;
            if (extra <= 0 || extra > pcm.Rate / 2) return;
            long lead = Math.Min(extra, 2112);
            var trimmed = new short[exact * pcm.Channels];
            Array.Copy(pcm.Samples, lead * pcm.Channels, trimmed, 0, trimmed.Length);
            pcm.Samples = trimmed;
        }

        // MARK: playing

        void Run()
        {
            Pcm pcm;
            try
            {
                pcm = Decode(ExtractTrack());
                Trim(pcm);
            }
            catch (Exception e)
            {
                Log.Write("music: " + e.Message);
                lock (gate) playing = false;
                return;
            }
            if (stop) return;

            int ch = pcm.Channels;
            long frames = pcm.Frames;
            // do not open on the same bar every time
            long pos = frames > 30L * pcm.Rate ? (long)(new Random().NextDouble() * (frames - 10L * pcm.Rate)) : 0;

            var format = new WaveOut.WAVEFORMATEX
            {
                wFormatTag = 1, nChannels = (ushort)ch, nSamplesPerSec = (uint)pcm.Rate,
                wBitsPerSample = 16, nBlockAlign = (ushort)(ch * 2), nAvgBytesPerSec = (uint)(pcm.Rate * ch * 2),
            };
            var ready = new AutoResetEvent(false);
            int err = WaveOut.waveOutOpen(out IntPtr hwo, WaveOut.WAVE_MAPPER, ref format, ready.SafeWaitHandle.DangerousGetHandle(),
                                          IntPtr.Zero, WaveOut.CALLBACK_EVENT);
            if (err != 0)
            {
                Log.Write("music: waveOutOpen failed, " + err);
                lock (gate) playing = false;
                return;
            }

            const int count = 4;
            int framesPer = pcm.Rate / 10;
            int hdrSize = Marshal.SizeOf(typeof(WaveOut.WAVEHDR));
            int flagsAt = (int)Marshal.OffsetOf(typeof(WaveOut.WAVEHDR), "dwFlags");
            var headers = new IntPtr[count];
            var buffers = new IntPtr[count];
            var block = new short[framesPer * ch];
            bool[] queued = new bool[count];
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
                        Fill(pcm, block, ref pos, frames, ch);
                        Marshal.Copy(block, 0, buffers[i], block.Length);
                        WaveOut.waveOutWrite(hwo, headers[i], hdrSize);
                        queued[i] = true;
                    }
                    ready.WaitOne(30);
                }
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

        void Fill(Pcm pcm, short[] block, ref long pos, long frames, int ch)
        {
            float g, t, st;
            lock (gate)
            {
                if (wantVolume >= 0)
                {
                    target = wantVolume;
                    float span = Math.Abs(target - gain);
                    step = wantFade <= 0 ? 1 : span / (wantFade * pcm.Rate);
                    wantVolume = -1;
                }
                g = gain;
                t = target;
                st = step;
            }
            short[] src = pcm.Samples;
            int n = block.Length / ch;
            for (int f = 0; f < n; f++)
            {
                if (g < t) g = Math.Min(g + st, t);
                else if (g > t) g = Math.Max(g - st, t);
                // a linear gain, as AVAudioPlayer's volume is
                long at = pos * ch;
                for (int c = 0; c < ch; c++)
                {
                    float v = src[at + c] * g;
                    block[f * ch + c] = (short)(v > 32767 ? 32767 : (v < -32768 ? -32768 : v));
                }
                pos++;
                if (pos >= frames) pos = 0;
            }
            lock (gate) gain = g;
        }
    }

    static class MF
    {
        public const int MF_VERSION = 0x00020070;
        public const int MFSTARTUP_LITE = 1;
        public const int FIRST_AUDIO_STREAM = unchecked((int)0xFFFFFFFD);
        public const int ALL_STREAMS = unchecked((int)0xFFFFFFFE);
        public const int SOURCE_READERF_ERROR = 0x1, SOURCE_READERF_ENDOFSTREAM = 0x2;

        public static readonly Guid MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid MediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        public static readonly Guid AudioFormat_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)] public static extern void MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, PreserveSig = false)]
        public static extern void MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr attributes, out IMFSourceReader reader);
    }

    // Only the methods used here are spelled out; the others hold their places in the vtable.
    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaType
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare();
        void GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int value);
        void GetUINT64(); void GetDouble(); void GetGUID(); void GetStringLength(); void GetString(); void GetAllocatedString();
        void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
        void SetUINT64(); void SetDouble();
        void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void GetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] out bool selected);
        void SetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType(int stream, int index, out IMFMediaType type);
        void GetCurrentMediaType(int stream, out IMFMediaType type);
        void SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
        void SetCurrentPosition();
        void ReadSample(int stream, int control, out int actualStream, out int flags, out long timestamp, out IMFSample sample);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble();
        void GetGUID(); void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob();
        void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUINT32();
        void SetUINT64(); void SetDouble(); void SetGUID(); void SetString(); void SetBlob(); void SetUnknown(); void LockStore();
        void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
        void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime(); void SetSampleTime(); void GetSampleDuration();
        void SetSampleDuration(); void GetBufferCount(); void GetBufferByIndex();
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        void Unlock();
        void GetCurrentLength(out int length);
    }
}
