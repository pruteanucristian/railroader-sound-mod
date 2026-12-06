using System;
using System.IO;

namespace DynamicTrackAcoustics.Core
{
    public sealed class WavData
    {
        public int Channels;
        public int SampleRate;
        /// <summary>Interleaved samples in [-1, 1].</summary>
        public float[] Samples;

        public int FrameCount => Channels > 0 ? Samples.Length / Channels : 0;
        public float DurationSeconds => SampleRate > 0 ? (float)FrameCount / SampleRate : 0f;

        /// <summary>Averages all channels into one (3D sources must be mono).</summary>
        public WavData ToMono()
        {
            if (Channels <= 1) return this;
            int frames = FrameCount;
            var mono = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                for (int c = 0; c < Channels; c++) sum += Samples[f * Channels + c];
                mono[f] = sum / Channels;
            }
            return new WavData { Channels = 1, SampleRate = SampleRate, Samples = mono };
        }
    }

    /// <summary>
    /// Minimal RIFF/WAVE reader (PCM 8/16/24/32-bit, IEEE float 32-bit, WAVE_FORMAT_EXTENSIBLE), so samples
    /// can be loaded from the mod folder at runtime without extra Unity modules.
    /// </summary>
    public static class WavReader
    {
        private const int FormatPcm = 1;
        private const int FormatFloat = 3;
        private const int FormatExtensible = 0xFFFE;

        public static WavData Read(byte[] data)
        {
            if (data == null || data.Length < 12 || Tag(data, 0) != "RIFF" || Tag(data, 8) != "WAVE")
                throw new InvalidDataException("Not a RIFF/WAVE file.");

            int format = 0, channels = 0, sampleRate = 0, bits = 0;
            int dataOffset = -1, dataLength = 0;
            int pos = 12;
            while (pos + 8 <= data.Length)
            {
                string id = Tag(data, pos);
                int size = BitConverter.ToInt32(data, pos + 4);
                int body = pos + 8;
                if (size < 0 || body + size > data.Length) size = data.Length - body; // tolerate truncated files

                if (id == "fmt ")
                {
                    if (size < 16) throw new InvalidDataException("fmt chunk too small.");
                    format = BitConverter.ToUInt16(data, body);
                    channels = BitConverter.ToUInt16(data, body + 2);
                    sampleRate = BitConverter.ToInt32(data, body + 4);
                    bits = BitConverter.ToUInt16(data, body + 14);
                    if (format == FormatExtensible && size >= 26) format = BitConverter.ToUInt16(data, body + 24);
                }
                else if (id == "data")
                {
                    dataOffset = body;
                    dataLength = size;
                }
                pos = body + size + (size & 1);
            }

            if (channels <= 0 || sampleRate <= 0) throw new InvalidDataException("Missing or invalid fmt chunk.");
            if (dataOffset < 0) throw new InvalidDataException("Missing data chunk.");

            int bytesPerSample = bits / 8;
            if (bytesPerSample <= 0) throw new InvalidDataException("Invalid bit depth.");
            int count = dataLength / bytesPerSample;
            count -= count % channels;
            var samples = new float[count];

            if (format == FormatFloat && bits == 32)
            {
                for (int i = 0; i < count; i++) samples[i] = BitConverter.ToSingle(data, dataOffset + i * 4);
            }
            else if (format == FormatPcm)
            {
                for (int i = 0; i < count; i++)
                {
                    int o = dataOffset + i * bytesPerSample;
                    switch (bits)
                    {
                        case 8: samples[i] = (data[o] - 128) / 128f; break;
                        case 16: samples[i] = BitConverter.ToInt16(data, o) / 32768f; break;
                        case 24: samples[i] = ((data[o] << 8 | data[o + 1] << 16 | data[o + 2] << 24) >> 8) / 8388608f; break;
                        case 32: samples[i] = BitConverter.ToInt32(data, o) / 2147483648f; break;
                        default: throw new InvalidDataException("Unsupported PCM bit depth: " + bits);
                    }
                }
            }
            else
            {
                throw new InvalidDataException("Unsupported WAVE format " + format + " / " + bits + " bit.");
            }

            return new WavData { Channels = channels, SampleRate = sampleRate, Samples = samples };
        }

        private static string Tag(byte[] d, int o)
        {
            return new string(new[] { (char)d[o], (char)d[o + 1], (char)d[o + 2], (char)d[o + 3] });
        }
    }
}
