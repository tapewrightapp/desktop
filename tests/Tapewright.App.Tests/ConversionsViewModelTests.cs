using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.App.Tests;

public sealed class ConversionsViewModelTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
    private readonly LibraryViewModel _library;
    private ConversionsViewModel _screen;

    public ConversionsViewModelTests()
    {
        _library = new LibraryViewModel(Path.Combine(_home, "library.db"), Path.Combine(_home, "none.db")) { Query = "The Lion King 1994" };
        _library.AddTypedCommand.Execute(null);
        _screen = new ConversionsViewModel(_home, _library) { Folder = Path.Combine(_home, "tapes") };
    }

    private Tape Tape => Assert.Single(_library.Recordable);

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    [Fact]
    public void A_running_conversion_shows_how_far_it_is()
    {
        JobItem job = Show(Status() with { Title = "The Lion King (1994) {imdb-tt0110357}" });

        Assert.Equal("The Lion King (1994)", job.Title);
        Assert.Equal("25%", job.Steps[0].Summary);
        Assert.Equal("About 5 minutes left", job.Summary); // 75 minutes of tape at 15 times playing speed.
        Assert.Equal("Conversions · 25%", _screen.TabText);
        Assert.False(job.CanClear);
    }

    [Fact]
    public void While_recording_it_says_how_far_behind_the_tape_it_is()
    {
        JobItem job = Show(Status() with { IsRecording = true });

        Assert.Equal("75 minutes behind the tape", job.Steps[0].Summary);
        Assert.Equal("Conversions · live", _screen.TabText);
    }

    [Fact]
    public void A_converter_that_vanished_is_noticed()
    {
        JobItem job = Show(Status() with { Updated = DateTimeOffset.UtcNow.AddMinutes(-5) });

        Assert.True(job.HasProblem);
        Assert.True(job.CanClear);
        Assert.Contains("Stopped unexpectedly", job.Summary);
    }

    [Fact]
    public void A_finished_tape_is_marked_as_recorded_once()
    {
        var report = new TapeReport("1", DateTimeOffset.UtcNow, 183154, 2, [new(TimeSpan.FromSeconds(368), "2 frames lost")], new Dictionary<string, string>(), "ab");
        ConversionStatus finished = Status() with { TapeId = Tape.Id, Finished = true, Files = [@"C:\tapes\The Lion King.mp4"], Report = report };
        Assert.Equal("The Lion King.mp4", Assert.Single(Show(finished).Files));
        Assert.NotNull(Tape.Recorded);
        Assert.Equal("0:06:08   2 frames lost", Assert.Single(_library.Selected!.Report!.Moments));

        _library.ToggleRecordedCommand.Execute(null);
        _screen = new ConversionsViewModel(_home, _library);
        Assert.Null(Tape.Recorded); // The user's own change is respected.
    }

    [Fact]
    public void Another_take_gets_another_name()
    {
        Assert.Equal("Film", _screen.FreeName("Film"));
        Directory.CreateDirectory(Path.Combine(_screen.Folder, "Masters"));
        File.WriteAllText(Path.Combine(_screen.Folder, "Masters", "Film.mkv"), string.Empty);
        Assert.Equal("Film - take 2", _screen.FreeName("Film"));
    }

    [Fact]
    public void Recordings_are_matched_to_tapes_by_name()
    {
        Assert.Equal(Tape.Id, _library.FindFor("The Lion King - full tape test")?.Id);
        Assert.Null(_library.FindFor("Aladdin"));
    }

    [Fact]
    public void At_least_one_copy_is_always_made_and_choices_are_kept()
    {
        _screen.WholeTape = false;
        Assert.True(_screen.MovieOnly);
        _screen.ShowDetails = true;

        _screen = new ConversionsViewModel(_home, _library);
        Assert.Equal((false, true, true), (_screen.WholeTape, _screen.MovieOnly, _screen.ShowDetails));
    }

    [Fact]
    public void A_tape_that_cannot_fit_is_refused_before_recording()
    {
        Assert.Null(_screen.SpaceProblem(-14));
        Assert.Contains("GB is free", _screen.SpaceProblem(int.MaxValue / 100), StringComparison.Ordinal);
    }

    [Fact]
    public void Recordings_nobody_has_converted_are_listed()
    {
        string path = Recorded("The Lion King (1994)");
        File.WriteAllText(Path.Combine(_screen.Folder, "Recordings", "holiday.mkv"), "not ours");
        _screen.FindRecordings();

        RecordingItem found = Assert.Single(_screen.Recordings);
        Assert.Equal((path, "The Lion King (1994)"), (found.Path, found.Title));
        Assert.Contains("matches The Lion King", found.Facts, StringComparison.Ordinal);
    }

    [Fact]
    public void A_recording_is_deleted_only_after_two_presses_and_with_a_finished_master()
    {
        string recording = Recorded("Film"), master = Path.Combine(_home, "Film.mkv");
        File.WriteAllLines(Path.Combine(_home, "conversions", "1.json.args"), ["--convert", recording]);
        var report = new TapeReport("1", DateTimeOffset.UtcNow, 10, 0, [], new Dictionary<string, string>(), "ab");
        JobItem job = Show(Status() with { Finished = true, Files = [master], Report = report });

        _screen.DeleteRecordingCommand.Execute(job);
        _screen.DeleteRecordingCommand.Execute(job);
        Assert.True(File.Exists(recording)); // The master is gone.

        File.WriteAllText(master, "frames");
        _screen.DeleteRecordingCommand.Execute(job);
        Assert.True(File.Exists(recording));
        _screen.DeleteRecordingCommand.Execute(job);
        Assert.False(File.Exists(recording));
        Assert.True(File.Exists(master));
    }

    [Fact]
    public void Settings_missing_from_an_older_file_keep_their_defaults()
    {
        string path = Path.Combine(_home, "old.json");
        File.WriteAllText(path, """{ "ShowDetails": true }""");
        Assert.Equal(new AppSettings { ShowDetails = true }, AppSettings.Load(path));
    }

    private string Recorded(string name)
    {
        string path = _screen.RecordingPath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "frames");
        File.WriteAllText(Path.ChangeExtension(path, ".frames.txt"), "times");
        return path;
    }

    private static ConversionStatus Status() => new(
        "Film", null, DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow, false, TimeSpan.FromMinutes(100),
        [new StepStatus("Make the lossless master", StepState.Working, TimeSpan.FromMinutes(25), 15, TimeSpan.FromMinutes(2), null)],
        ["started"], [], false, null);

    private JobItem Show(ConversionStatus status)
    {
        status.Write(Path.Combine(_home, "conversions", "1.json"));
        _screen.Update();
        return Assert.Single(_screen.Jobs);
    }
}
