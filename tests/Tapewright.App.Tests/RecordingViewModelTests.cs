using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.Core;

namespace Tapewright.App.Tests;

public sealed class RecordingViewModelTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
    private readonly LibraryViewModel _library;
    private readonly RecordingViewModel _screen;

    public RecordingViewModelTests()
    {
        _library = new LibraryViewModel(Path.Combine(_home, "library.db"), Path.Combine(_home, "none.db"));
        var settings = new SettingsViewModel(Path.Combine(_home, "settings.json")) { Folder = Path.Combine(_home, "tapes") };
        _screen = new RecordingViewModel("tests", _library, new ConversionsViewModel(_home, settings, _library));
    }

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    [Fact]
    public void Mono_sound_comes_with_advice_unless_it_is_off()
    {
        _screen.ShowSound(SoundTrack.Stereo);
        Assert.Equal("Hi-Fi stereo", _screen.SoundTrackText);
        Assert.Null(_screen.SoundAdvice);

        _screen.ShowSound(SoundTrack.Linear);
        Assert.Contains("mono sound track", _screen.SoundAdvice, StringComparison.Ordinal);

        _screen.Settings.VcrAdvice = false;
        _screen.ShowSound(SoundTrack.Linear);
        Assert.Null(_screen.SoundAdvice);
        Assert.Equal("Linear, mono", _screen.SoundTrackText);
    }

    [Fact]
    public void Losing_stereo_while_recording_says_when()
    {
        (_screen.IsRecording, _screen.Position) = (true, TimeSpan.FromMinutes(61));
        _screen.ShowSound(SoundTrack.Stereo);
        _screen.ShowSound(SoundTrack.Linear);
        _screen.Position = TimeSpan.FromMinutes(62);
        _screen.ShowSound(SoundTrack.Linear);
        Assert.Contains("at about 1:01:00", _screen.SoundAdvice, StringComparison.Ordinal);

        _screen.ShowSound(SoundTrack.Stereo);
        Assert.Null(_screen.SoundAdvice);
    }

    [Fact]
    public void Advice_about_noise_reduction_stays_away_once_read()
    {
        Assert.True(_screen.Settings.ShowNoiseReductionAdvice);
        _screen.Settings.HideNoiseReductionAdviceCommand.Execute(null);
        Assert.False(_screen.Settings.ShowNoiseReductionAdvice);
    }
}
