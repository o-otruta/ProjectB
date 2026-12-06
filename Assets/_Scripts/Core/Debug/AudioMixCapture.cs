#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>
    /// Captures final mixed audio from the scene's active <see cref="AudioListener"/> into a preallocated buffer
    /// via <see cref="OnAudioFilterRead"/> (zero audio-thread allocations) and writes a 16-bit PCM WAV file.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioMixCapture : MonoBehaviour
    {
        private float[] sampleBuffer;
        private int writeIndex;
        private int sampleRate;
        private int channels = 2;
        private volatile bool isCapturing;

        public bool IsCapturing => isCapturing;
        public int CapturedSamples => writeIndex;
        public float CapturedDurationSeconds => (sampleRate > 0 && channels > 0) ? (float)writeIndex / (sampleRate * channels) : 0f;

        public void BeginCapture(float maxSeconds)
        {
            isCapturing = false;
            sampleRate = AudioSettings.outputSampleRate;
            if (sampleRate <= 0) sampleRate = 48000;
            channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;

            int totalSamples = Mathf.CeilToInt(Mathf.Max(1f, maxSeconds) * sampleRate * channels);
            if (sampleBuffer == null || sampleBuffer.Length < totalSamples)
            {
                sampleBuffer = new float[totalSamples];
            }

            writeIndex = 0;
            Thread.MemoryBarrier();
            isCapturing = true;
        }

        public void StopCapture()
        {
            isCapturing = false;
            Thread.MemoryBarrier();
        }

        private void OnAudioFilterRead(float[] data, int channelCount)
        {
            if (!isCapturing || sampleBuffer == null || data == null || data.Length == 0) return;
            if (channelCount > 0) channels = channelCount;

            int idx = writeIndex;
            int remaining = sampleBuffer.Length - idx;
            if (remaining <= 0)
            {
                isCapturing = false;
                return;
            }

            int count = data.Length < remaining ? data.Length : remaining;
            Array.Copy(data, 0, sampleBuffer, idx, count);
            writeIndex = idx + count;
            if (writeIndex >= sampleBuffer.Length)
            {
                isCapturing = false;
            }
        }

        public bool StopAndWriteWav(string filePath, out float peakDbfs, out float rmsDbfs)
        {
            StopCapture();
            peakDbfs = -120f;
            rmsDbfs = -120f;

            int count = Mathf.Min(writeIndex, sampleBuffer != null ? sampleBuffer.Length : 0);
            if (count <= 0 || string.IsNullOrEmpty(filePath)) return false;

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            double sumSq = 0.0;
            float maxAbs = 0f;
            for (int i = 0; i < count; i++)
            {
                float s = sampleBuffer[i];
                float a = s < 0f ? -s : s;
                if (a > maxAbs) maxAbs = a;
                sumSq += (double)s * s;
            }

            if (maxAbs > 1e-6f) peakDbfs = 20f * Mathf.Log10(maxAbs);
            double rms = Math.Sqrt(sumSq / count);
            if (rms > 1e-6) rmsDbfs = 20f * (float)Math.Log10(rms);

            int ch = Mathf.Max(1, channels);
            int sr = Mathf.Max(8000, sampleRate);
            int dataBytes = count * 2;

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                // RIFF header
                bw.Write((byte)'R'); bw.Write((byte)'I'); bw.Write((byte)'F'); bw.Write((byte)'F');
                bw.Write(36 + dataBytes);
                bw.Write((byte)'W'); bw.Write((byte)'A'); bw.Write((byte)'V'); bw.Write((byte)'E');

                // fmt chunk
                bw.Write((byte)'f'); bw.Write((byte)'m'); bw.Write((byte)'t'); bw.Write((byte)' ');
                bw.Write(16); // PCM
                bw.Write((short)1); // audio format = PCM
                bw.Write((short)ch);
                bw.Write(sr);
                bw.Write(sr * ch * 2);
                bw.Write((short)(ch * 2));
                bw.Write((short)16);

                // data chunk
                bw.Write((byte)'d'); bw.Write((byte)'a'); bw.Write((byte)'t'); bw.Write((byte)'a');
                bw.Write(dataBytes);

                for (int i = 0; i < count; i++)
                {
                    float clamped = Mathf.Clamp(sampleBuffer[i], -1f, 1f);
                    short pcm = (short)Mathf.RoundToInt(clamped * 32767f);
                    bw.Write(pcm);
                }
            }

            return true;
        }
    }
}
#endif
