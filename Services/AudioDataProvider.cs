using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;

namespace AudioAnalyzer.Services;

/// <summary>
/// Centralizes audio file loading to eliminate redundant I/O.
/// Loads the file ONCE and provides mono float[] samples to all analyzers.
/// Supports broad sample rates (8kHz - 192kHz+) and bitrates across MP3, WAV, FLAC, M4A, AIFF, OGG, etc.
/// </summary>
public sealed class AudioDataProvider
{
    /// <summary>
    /// Loads an audio file and converts it to mono float[] samples.
    /// This should be called ONCE per analysis, and the result shared across all services.
    /// </summary>
    public (float[] MonoSamples, int SampleRate) LoadMono(string filePath, CancellationToken cancellationToken = default)
    {
        var (sampleProvider, waveStream) = AudioReaderFactory.CreateReader(filePath);
        using (waveStream)
        {
            var sampleRate = waveStream.WaveFormat.SampleRate;
            var channels = waveStream.WaveFormat.Channels;

            // Estimate total mono samples based on duration to pre-allocate capacity
            var estimatedMono = (int)(waveStream.TotalTime.TotalSeconds * sampleRate);
            var samples = estimatedMono > 0 ? new List<float>(estimatedMono + 1024) : new List<float>();

            const int ChunkSize = 65536; // 64K floats buffer rented from pool
            float[] buffer = ArrayPool<float>.Shared.Rent(ChunkSize);

            try
            {
                int read;
                while ((read = sampleProvider.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (channels == 1)
                    {
                        for (int i = 0; i < read; i++)
                        {
                            samples.Add(buffer[i]);
                        }
                    }
                    else if (channels == 2)
                    {
                        for (int i = 0; i < read; i += 2)
                        {
                            float left = buffer[i];
                            float right = (i + 1 < read) ? buffer[i + 1] : left;
                            samples.Add((left + right) * 0.5f);
                        }
                    }
                    else
                    {
                        // Multichannel surround (e.g. 5.1 / 7.1)
                        for (int i = 0; i < read; i += channels)
                        {
                            float sum = 0f;
                            int count = 0;
                            for (int c = 0; c < channels && (i + c) < read; c++)
                            {
                                sum += buffer[i + c];
                                count++;
                            }
                            samples.Add(count > 0 ? sum / count : 0f);
                        }
                    }
                }
            }
            finally
            {
                ArrayPool<float>.Shared.Return(buffer);
            }

            LoggerService.Log($"AudioDataProvider.LoadMono - Loaded {samples.Count} mono samples @ {sampleRate}Hz ({channels} ch) from: {filePath}");
            return (samples.ToArray(), sampleRate);
        }
    }
}
