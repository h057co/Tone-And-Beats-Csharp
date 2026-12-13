using System.IO;
using AudioAnalyzer.Infrastructure;
using Xunit;

namespace AudioAnalyzer.Tests;

public class FilePickerServiceTests
{
    private readonly FilePickerService _filePickerService = new();

    [Theory]
    [InlineData("song.mp3")]
    [InlineData("song.wav")]
    [InlineData("song.flac")]
    [InlineData("song.m4a")]
    [InlineData("song.aac")]
    [InlineData("song.aiff")]
    [InlineData("song.aif")]
    [InlineData("song.ogg")]
    [InlineData("song.wma")]
    [InlineData("SONG.MP3")]
    [InlineData("track.FLAC")]
    [InlineData("MASTER.AIFF")]
    public void ValidateAudioFile_RecognizesAllSupportedFormats(string filename)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), filename);
        File.WriteAllText(tempFile, "mock audio header");

        try
        {
            var isValid = _filePickerService.ValidateAudioFile(tempFile);
            Assert.True(isValid, $"Format '{Path.GetExtension(filename)}' should be recognized as a valid audio format.");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("document.pdf")]
    [InlineData("script.ps1")]
    [InlineData("executable.exe")]
    [InlineData("archive.zip")]
    [InlineData("photo.png")]
    public void ValidateAudioFile_RejectsNonAudioFormats(string filename)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), filename);
        File.WriteAllText(tempFile, "not audio");

        try
        {
            var isValid = _filePickerService.ValidateAudioFile(tempFile);
            Assert.False(isValid, $"Extension '{Path.GetExtension(filename)}' should be rejected.");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void ValidateAudioFile_ReturnsFalse_ForNonExistentFile()
    {
        var result = _filePickerService.ValidateAudioFile(@"C:\NonExistent\FakeFile.wav");
        Assert.False(result);
    }
}
