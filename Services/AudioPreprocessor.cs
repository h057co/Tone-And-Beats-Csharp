using System;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AudioAnalyzer.Services;

public class AudioPreprocessor
{
    /// <summary>
    /// Resamples the input audio to 44.1kHz Mono 16-bit WAV, as required by Essentia RhythmExtractor2013.
    /// Extracts a representative 60-second segment avoiding intro silence.
    /// </summary>
    public async Task<string?> PrepareForEssentiaAsync(string inputFilePath)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}_prep.wav");

        try
        {
            await Task.Run(() =>
            {
                var (sampleProvider, waveStream) = AudioReaderFactory.CreateReader(inputFilePath);
                using (waveStream)
                {
                    double totalSec = waveStream.TotalTime.TotalSeconds;

                    // Segment extraction: if track is long enough, skip intro to hit the main beat
                    if (totalSec > 75)
                    {
                        // For tracks > 75s, start at 30s to skip intro and capture 60s
                        double startSec = Math.Min(30, totalSec - 65);
                        if (startSec > 0)
                        {
                            waveStream.CurrentTime = TimeSpan.FromSeconds(startSec);
                        }
                    }
                    else if (totalSec > 45)
                    {
                        // For tracks between 45s and 75s, start at 10s
                        double startSec = Math.Min(10, totalSec - 40);
                        if (startSec > 0)
                        {
                            waveStream.CurrentTime = TimeSpan.FromSeconds(startSec);
                        }
                    }
                    // For tracks <= 45s, start at 0s (take entire track)
                    
                    // Resample to 44.1kHz (Essentia's native rhythm extractor sample rate)
                    var resampler = new WdlResamplingSampleProvider(sampleProvider, 44100);
                    
                    // Convert to Mono if needed
                    var mono = resampler.ToMono();

                    // Take up to 60 seconds of audio
                    var segment = mono.Take(TimeSpan.FromSeconds(60));

                    // Write to 16-bit PCM WAV
                    WaveFileWriter.CreateWaveFile16(tempPath, segment);
                }
            });

            return tempPath;
        }
        catch (Exception ex)
        {
            LoggerService.Log($"AudioPreprocessor.PrepareForEssentiaAsync failed: {ex.Message}");
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
            return null;
        }
    }
}
