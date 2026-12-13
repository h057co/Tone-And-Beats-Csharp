using System.IO;
using AudioAnalyzer.Models;
using AudioAnalyzer.Services;
using Xunit;

namespace AudioAnalyzer.Tests;

public class StorageServiceTests
{
    [Fact]
    public async Task SaveAndLoadBpmAnalysis_ReturnsPersistedResult()
    {
        var storage = new StorageService();
        var tempAudioPath = Path.Combine(Path.GetTempPath(), $"test_audio_{Guid.NewGuid():N}.mp3");

        var expected = new BpmAnalysisResult
        {
            PrimaryBpm = 128.0,
            Confidence = 0.95,
            BeatsCount = 256,
            EngineVersion = "TestEngine"
        };

        try
        {
            await storage.SaveBpmAnalysisAsync(tempAudioPath, expected);
            var loaded = await storage.LoadBpmAnalysisAsync(tempAudioPath);

            Assert.NotNull(loaded);
            Assert.Equal(expected.PrimaryBpm, loaded.PrimaryBpm);
            Assert.Equal(expected.Confidence, loaded.Confidence);
            Assert.Equal(expected.BeatsCount, loaded.BeatsCount);
        }
        finally
        {
            // Clean up cache file if created
            var hashBytes = System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(tempAudioPath).ToLowerInvariant()));
            var hash = Convert.ToHexString(hashBytes)[..16];
            var cacheFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ToneAndBeats",
                "Analysis",
                $"{hash}_bpm.json");

            if (File.Exists(cacheFile))
            {
                File.Delete(cacheFile);
            }
        }
    }

    [Fact]
    public async Task LoadBpmAnalysis_IsCaseInsensitiveForFilePath()
    {
        var storage = new StorageService();
        var testPath = @"C:\Music\Song_Rock_120BPM.wav";
        var testPathLower = @"c:\music\song_rock_120bpm.wav";

        var result = new BpmAnalysisResult
        {
            PrimaryBpm = 120.0,
            Confidence = 0.88
        };

        await storage.SaveBpmAnalysisAsync(testPath, result);
        var loaded = await storage.LoadBpmAnalysisAsync(testPathLower);

        Assert.NotNull(loaded);
        Assert.Equal(120.0, loaded.PrimaryBpm);
    }
}
