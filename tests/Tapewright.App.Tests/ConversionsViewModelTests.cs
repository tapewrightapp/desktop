using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.App.Tests;

public sealed class ConversionsViewModelTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
    private readonly LibraryViewModel _library;
    private readonly SettingsViewModel _settings;
    private ConversionsViewModel _screen;

    public ConversionsViewModelTests()
    {
        _library = new LibraryViewModel(Path.Combine(_home, "library.db"), Path.Combine(_home, "none.db")) { Query = "The Lion King 1994" };
        _library.AddTypedCommand.Execute(null);
        _settings = new SettingsViewModel(SettingsPath) { Folder = Path.Combine(_home, "tapes") };
        _screen = new ConversionsViewModel(_home, _settings, _library);
    }

    private string SettingsPath => Path.Combine(_home, "settings.json");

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
        Assert.Equal("Recordings · 25%", _screen.TabText);
        Assert.False(job.CanClear);
    }

    [Fact]
    public void While_recording_it_says_how_far_behind_the_tape_it_is()
    {
        JobItem job = Show(Status() with { IsRecording = true });

        Assert.Equal("75 minutes behind the tape", job.Steps[0].Summary);
        Assert.Equal("Recordings · live", _screen.TabText);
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
        _screen = new ConversionsViewModel(_home, _settings, _library);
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
    public void One_switch_leaves_only_the_recording_and_remembers_the_choices()
    {
        Assert.Equal((true, Extras.All), (_settings.Current.MakesFiles, _settings.Current.Extras)); // Everything starts on.
        _settings.CleanUp = false;
        _settings.MakeFiles = false;
        Assert.Equal((false, true, "Keeps only the recording."), (_settings.Current.MakesFiles, _settings.StopAtEnd, _settings.FilesText));

        var later = new SettingsViewModel(SettingsPath) { MakeFiles = true };
        Assert.Equal((true, Extras.All & ~Extras.CleanUp), (later.Current.MakesFiles, later.Current.Extras));
        later.ResetCommand.Execute(null);
        Assert.Equal(new AppSettings { Folder = _settings.Folder }, later.Current);
    }

    [Fact]
    public void Nothing_to_make_is_said_instead_of_started()
    {
        _settings.Master = _settings.WholeTape = _settings.MovieOnly = false;
        _screen.Convert(Recorded("Film"));
        Assert.Contains("nothing to make", _screen.Problem, StringComparison.Ordinal);
        Assert.Empty(_screen.Jobs);
    }

    [Fact]
    public void A_tape_that_cannot_fit_is_refused_before_recording()
    {
        Assert.Null(_screen.SpaceProblem(-14));
        Assert.Contains("GB is free", _screen.SpaceProblem(int.MaxValue / 100), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_recording_is_listed_with_its_film()
    {
        string path = Recorded("The Lion King (1994)");
        File.WriteAllText(Path.Combine(_screen.Folder, "Recordings", "holiday.mkv"), "not ours");
        _screen.FindRecordings();

        RecordingEntry found = Assert.Single(_screen.Entries);
        Assert.Equal((path, "The Lion King (1994)", Tape.Id), (found.Path, found.Title, found.Film?.Id));
        Assert.True(found.CanConvert);
        Assert.True(found.IsWhole); // Recorded before Tapewright noted how recordings end.
        Assert.Equal(path, found.ToWatch);
    }

    [Fact]
    public void A_recording_stopped_early_is_a_part_of_the_tape_and_does_not_mark_the_film()
    {
        string recording = Recorded("The Lion King (1994)", seconds: 64, end: "you");
        File.WriteAllLines(Path.Combine(_home, "conversions", "1.json.args"), ["--convert", recording]);
        var report = new TapeReport("1", DateTimeOffset.UtcNow, 10, 0, [], new Dictionary<string, string>(), "ab");
        Show(Status() with { Finished = true, TapeId = Tape.Id, Report = report });

        RecordingEntry entry = Assert.Single(_screen.Entries);
        Assert.Equal((false, "Part of the tape"), (entry.IsWhole, entry.WholeText));
        Assert.Contains("1:04 · ", entry.Facts, StringComparison.Ordinal);
        Assert.Contains("Stopped by you", entry.Facts, StringComparison.Ordinal);
        Assert.Null(Tape.Recorded);
        Assert.False(entry.CanConvert);

        entry.IsWhole = true;
        Assert.NotNull(Tape.Recorded);
        entry.IsWhole = false;
        Assert.Null(Tape.Recorded);
        Assert.False(new ConversionsViewModel(_home, _settings, _library).Entries.Single().IsWhole); // Remembered.
    }

    [Fact]
    public void A_recording_that_reached_the_end_of_the_tape_is_whole()
    {
        Recorded("Holiday", seconds: 5, end: "tape");
        _screen.FindRecordings();
        RecordingEntry entry = Assert.Single(_screen.Entries);
        Assert.Equal((true, null), (entry.IsWhole, entry.Film));
        Assert.Contains("Stopped at the end of the tape", entry.Facts, StringComparison.Ordinal);
    }

    [Fact]
    public void A_recording_can_be_renamed_and_given_a_film_until_files_are_made()
    {
        string recording = Recorded("Tape 2026-12-21 22.39", seconds: 5, end: "you");
        _screen.FindRecordings();
        RecordingEntry entry = Assert.Single(_screen.Entries);
        Assert.Null(entry.Film);

        entry.Choice = entry.Choices.Single(c => c.Tape?.Id == Tape.Id);
        Assert.Equal(Tape.Id, _screen.FilmOf(recording)?.Id);
        _screen.EditCommand.Execute(entry);
        entry.NewName = "Lion King: the first minute";
        _screen.SaveNameCommand.Execute(entry);

        string renamed = Path.Combine(_screen.Folder, "Recordings", "Lion King the first minute.mkv");
        Assert.Equal(renamed, Assert.Single(_screen.Entries).Path);
        Assert.False(File.Exists(recording));
        Assert.True(File.Exists(Path.ChangeExtension(renamed, ".frames.txt")) && File.Exists(Path.ChangeExtension(renamed, ".end.txt")));
        Assert.Equal(Tape.Id, _screen.FilmOf(renamed)?.Id); // The film went with it.

        entry.Choice = entry.Choices[0];
        Assert.Null(_screen.FilmOf(renamed));
    }

    [Fact]
    public void Checks_and_backups_are_shown_with_the_recording_their_master_came_from()
    {
        string recording = Recorded("Film"), master = Path.Combine(_home, "Film - Master.mkv");
        File.WriteAllText(master, "frames");
        var report = new TapeReport("1", DateTimeOffset.UtcNow, 10, 0, [], new Dictionary<string, string>(), "ab");
        string conversions = Path.Combine(_home, "conversions");
        File.WriteAllLines(Path.Combine(conversions, "1.json.args"), ["--convert", recording]);
        (Status() with { Finished = true, Files = [master], Report = report }).Write(Path.Combine(conversions, "1.json"));
        File.WriteAllLines(Path.Combine(conversions, "2.json.args"), ["--check", master]);
        (Status() with { Finished = true }).Write(Path.Combine(conversions, "2.json"));
        _screen.Update();
        _screen.FindRecordings();

        RecordingEntry entry = Assert.Single(_screen.Entries);
        Assert.Equal(["Master checked again", "Master and copies"], entry.Jobs.Select(j => j.KindText).Order().Reverse());
        Assert.Equal(master, entry.Lossless);
    }

    [Fact]
    public void The_length_comes_from_the_end_of_the_timing_log()
    {
        string recording = Recorded("Film", seconds: 3725);
        Assert.Equal(3725, RecordingFile.LengthOf(recording)!.Value.TotalSeconds, 1);
        Assert.Null(RecordingFile.LengthOf(Path.Combine(_home, "none.mkv")));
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
    public void The_start_of_the_movie_can_be_chosen_once_there_is_a_copy()
    {
        string recording = Recorded("Film"), copy = Path.Combine(_home, "Film.mp4");
        File.WriteAllLines(Path.Combine(_home, "conversions", "1.json.args"), ["--convert", recording]);
        var report = new TapeReport("1", DateTimeOffset.UtcNow, 10, 0, [], new Dictionary<string, string>(), "ab")
        {
            Contents = new(TimeSpan.Zero, TimeSpan.FromMinutes(100), TimeSpan.FromSeconds(622.4)),
            Starts = new Dictionary<string, TimeSpan> { ["Film.mp4"] = TimeSpan.Zero },
        };
        File.WriteAllText(copy, "pictures");
        JobItem job = Show(Status() with { Finished = true, Files = [copy], Report = report });
        Assert.Equal((true, "The movie starts at 0:10:22."), (job.CanMoveStart, job.StartText));

        _screen.ChooseStartCommand.Execute(job);
        Assert.Equal("0:10:22.4", job.Picker!.Text);
        job.Picker.MoveCommand.Execute("-10");
        Assert.Equal(TimeSpan.FromSeconds(612.4), job.Picker.Time);
        job.Picker.Text = "9:99:99";
        Assert.False(job.Picker.IsValid);
        _screen.CloseStartCommand.Execute(job);
        Assert.Null(job.Picker);

        File.Delete(copy);
        Assert.False(job.CanMoveStart);
    }

    [Fact]
    public void A_checked_backup_is_shown_in_the_library()
    {
        Assert.Null(Tape.BackedUp);
        JobItem job = Show(Status() with { Title = "The Lion King (1994) {imdb-tt0110357}" + MasterBackup.Mark, TapeId = Tape.Id, Finished = true });
        Assert.Equal("The Lion King (1994), backup", job.Title);
        Assert.NotNull(Tape.BackedUp);
        Assert.Null(Tape.Recorded);
    }

    [Fact]
    public void Backing_up_needs_a_folder()
    {
        _screen.BackUpCommand.Execute(Show(Status() with { Finished = true }));
        Assert.Contains("Settings", _screen.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1:02:03.5", 3723.5)]
    [InlineData("10:22", 622.0)]
    [InlineData("45", 45.0)]
    [InlineData("ten", null)]
    [InlineData("1:2:3:4", null)]
    [InlineData("-5", null)]
    public void Times_are_read_the_way_people_write_them(string text, double? seconds) =>
        Assert.Equal(seconds, StartPicker.Read(text)?.TotalSeconds);

    [Fact]
    public void A_second_correction_replaces_the_first()
    {
        string[] once = ConversionsViewModel.WithStart(["--convert", "a.mkv"], TimeSpan.FromSeconds(622.4));
        Assert.Equal(["--convert", "a.mkv", "--movie-from", "00:10:22.4000000", "--replace", "true"], once);
        Assert.Equal(["--convert", "a.mkv", "--movie-from", "00:00:05", "--replace", "true"], ConversionsViewModel.WithStart(once, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Settings_missing_from_an_older_file_keep_their_defaults()
    {
        string path = Path.Combine(_home, "old.json");
        File.WriteAllText(path, """{ "ShowDetails": true }""");
        Assert.Equal(new AppSettings { ShowDetails = true }, AppSettings.Load(path));
    }

    private string Recorded(string name, int seconds = 0, string? end = null)
    {
        string path = _screen.RecordingPath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "frames");
        // As ffmpeg writes it: a header, then video (0) and sound (1) packets with their times.
        string[] times = seconds == 0 ? ["times"] :
        [
            "#tb 0: 1/90000", "#tb 1: 1/48000",
            .. Enumerable.Range(0, 300).SelectMany(i => new[] { $"0, {(seconds * 90000L) - ((299 - i) * 3003),10}, 0, 3003, 512, 0x0", $"1, {i * 2400,10}, 0, 2400, 9600, 0x0" }),
        ];
        File.WriteAllLines(Path.ChangeExtension(path, ".frames.txt"), times);
        if (end is not null)
        {
            File.WriteAllText(Path.ChangeExtension(path, ".end.txt"), end);
        }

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
