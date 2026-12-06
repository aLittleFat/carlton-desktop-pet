using System;
using System.IO;
using System.Media;

namespace CarltonDesktopPet
{
    /// <summary>
    /// Synthesizes gentle in-memory WAV chimes so no external audio files are required.
    /// </summary>
    public static class SoundEngine
    {
        private static byte[] _spinWav;
        private static byte[] _turboWav;
        private static byte[] _popWav;
        private static byte[] _stackWav;
        private static byte[] _sleepWav;
        private static bool _initialized;

        public static bool Enabled { get; set; }

        static SoundEngine()
        {
            Enabled = true;
        }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                _spinWav = GenerateChime(new[] { 587.33, 783.99, 987.77 }, 0.065, 0.14);
                _turboWav = GenerateChime(new[] { 783.99, 987.77, 1174.66, 1567.98 }, 0.052, 0.14);
                _popWav = GenerateSlide(360.0, 740.0, 0.11, 0.16);
                _stackWav = GenerateChime(new[] { 523.25, 659.25, 783.99 }, 0.06, 0.13);
                _sleepWav = GenerateChime(new[] { 523.25, 440.0, 392.0 }, 0.11, 0.10);
            }
            catch
            {
                // Audio is purely decorative; ignore errors on headless/no-audio systems
            }
        }

        public static void PlaySpin(bool turbo)
        {
            PlayBytes(turbo ? _turboWav : _spinWav);
        }

        public static void PlayPop()
        {
            PlayBytes(_popWav);
        }

        public static void PlayStack()
        {
            PlayBytes(_stackWav);
        }

        public static void PlaySleep()
        {
            PlayBytes(_sleepWav);
        }

        private static void PlayBytes(byte[] wav)
        {
            if (!Enabled || wav == null) return;
            try
            {
                var ms = new MemoryStream(wav, false);
                var player = new SoundPlayer(ms);
                player.Play();
            }
            catch
            {
                // Ignore audio playback errors
            }
        }

        private static byte[] GenerateChime(double[] freqs, double noteSeconds, double volume)
        {
            const int sampleRate = 22050;
            int samplesPerNote = (int)(sampleRate * noteSeconds);
            int tailSamples = (int)(sampleRate * 0.08);
            int totalSamples = freqs.Length * samplesPerNote + tailSamples;
            short[] pcm = new short[totalSamples];

            for (int n = 0; n < freqs.Length; n++)
            {
                double f = freqs[n];
                int start = n * samplesPerNote;
                int len = samplesPerNote + tailSamples;
                for (int i = 0; i < len && (start + i) < totalSamples; i++)
                {
                    double t = (double)i / sampleRate;
                    double env = Math.Exp(-t * 16.0) * Math.Min(1.0, i / 120.0);
                    double sample = (Math.Sin(2.0 * Math.PI * f * t) * 0.75 +
                                     Math.Sin(2.0 * Math.PI * f * 2.0 * t) * 0.25) * env * volume;
                    int idx = start + i;
                    int mixed = pcm[idx] + (int)(sample * 32767.0);
                    if (mixed > 32767) mixed = 32767;
                    if (mixed < -32768) mixed = -32768;
                    pcm[idx] = (short)mixed;
                }
            }

            return BuildWav(pcm, sampleRate);
        }

        private static byte[] GenerateSlide(double fStart, double fEnd, double seconds, double volume)
        {
            const int sampleRate = 22050;
            int totalSamples = (int)(sampleRate * seconds);
            short[] pcm = new short[totalSamples];
            double phase = 0.0;

            for (int i = 0; i < totalSamples; i++)
            {
                double u = (double)i / totalSamples;
                double freq = fStart + (fEnd - fStart) * (1.0 - (1.0 - u) * (1.0 - u));
                phase += 2.0 * Math.PI * freq / sampleRate;
                double env = Math.Sin(Math.PI * u) * (1.0 - 0.3 * u);
                double val = Math.Sin(phase) * env * volume;
                pcm[i] = (short)(val * 32767.0);
            }

            return BuildWav(pcm, sampleRate);
        }

        private static byte[] BuildWav(short[] pcm, int sampleRate)
        {
            int dataBytes = pcm.Length * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(new[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new[] { 'W', 'A', 'V', 'E' });
                bw.Write(new[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);
                for (int i = 0; i < pcm.Length; i++)
                {
                    bw.Write(pcm[i]);
                }
                return ms.ToArray();
            }
        }
    }
}
