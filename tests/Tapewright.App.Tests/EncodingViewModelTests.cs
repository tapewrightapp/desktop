using Tapewright.Core;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Tests;

public sealed class EncodingViewModelTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    private string SettingsPath => Path.Combine(_home, "settings.json");

    public void Dispose() => Directory.Delete(_home, true);

    [Fact]
    public void ListsMatchTheCodecsTheyStandFor()
    {
        (SettingsViewModel settings, EncodingViewModel view) = Open();
        var seen = new List<string>();
        for (int i = 0; i < EncodingViewModel.Videos.Count; i++)
        {
            view.Video = i;
            seen.Add($"{EncodingViewModel.Videos[i].Name} {settings.Encoding.Video}");
        }

        Assert.Equal(["H.265 (HEVC) H265", "H.264 (AVC) H264", "AV1 Av1", "DNxHR HQ DnxHr"], seen);
        Assert.Equal(Enum.GetNames<CopyAudio>().Length, EncodingViewModel.Audios.Count);
        Assert.Equal(Enum.GetNames<LosslessAudio>().Length, EncodingViewModel.MasterAudios.Count);

        for (int i = 0; i < 4; i++)
        {
            view.Recording = view.MasterVideo = i;
            Assert.Equal((i, i), (view.Recording, view.MasterVideo));
            Assert.StartsWith(EncodingViewModel.Recordings[i].Name[..3], i == 3 ? "Uncompressed" : EncodingViewModel.RecordingName(settings.Encoding), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ExplainsAndForgetsWhatCannotWork()
    {
        (SettingsViewModel settings, EncodingViewModel view) = Open();
        view.Parameters = "crf=18 -y";
        Assert.NotNull(view.Problem);
        Assert.Null(settings.Encoding.Parameters);

        view.Parameters = "psy-rd=1.5";
        Assert.Null(view.Problem);
        Assert.Contains("psy-rd=1.5", new SettingsViewModel(SettingsPath).Encoding.Parameters, StringComparison.Ordinal);

        view.ResetCommand.Execute(null);
        Assert.Equal(new EncodingOptions(), settings.Encoding);
    }

    private (SettingsViewModel Settings, EncodingViewModel View) Open()
    {
        var settings = new SettingsViewModel(SettingsPath) { UseNvidia = false };
        return (settings, new EncodingViewModel(settings, new FfmpegSetup(_home), new HttpClient()));
    }
}
