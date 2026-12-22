using System.Text.Json;
using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.Cli;
using Tapewright.Core;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.App.Tests;

public sealed class CommandLineTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
    private readonly StringWriter _output = new(), _errors = new();

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Theory]
    [InlineData("There is no command", "rewind")]
    [InlineData("needs a value", "record", "--tape")]
    [InlineData("needs a value", "record", "--tape", "--json")]
    [InlineData("has no option --tapes", "record", "--tapes", "1")]
    [InlineData("takes no value", "record", "--detach=yes")]
    [InlineData("quotes", "add", "The", "Lion", "King")]
    [InlineData("was not expected", "record", "tape.mkv")]
    [InlineData("which file", "convert")]
    [InlineData("either --tape or --name", "record", "--tape", "1", "--name", "One")]
    [InlineData("at least 1, not \"0\"", "record", "--max-minutes", "0")]
    [InlineData("There is no file", "check", "nowhere.mkv")]
    public async Task A_mistake_is_explained_and_does_nothing(string expected, params string[] args)
    {
        Assert.Equal(2, await RunAsync(args));
        Assert.Contains(expected, _errors.ToString(), StringComparison.Ordinal);
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public async Task Help_lists_every_option_that_people_need()
    {
        Assert.Equal(0, await RunAsync());
        foreach (string word in new[] { "--tape", "--folder", "--detach", "--json", " stop ", " status ", " convert ", " check ", " tapes ", " recordings ", " add ", " devices ", " setup " })
        {
            Assert.Contains(word, _output.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Tapes_can_be_added_and_listed_for_other_programs()
    {
        Assert.Equal(0, await RunAsync("add", "Our Summer 1991"));
        _output.GetStringBuilder().Clear();
        Assert.Equal(0, await RunAsync("tapes", "--json"));
        using var tapes = JsonDocument.Parse(_output.ToString());
        JsonElement tape = Assert.Single(tapes.RootElement.EnumerateArray());
        Assert.Equal(("Our Summer", 1991), (tape.GetProperty("title").GetString(), tape.GetProperty("year").GetInt32()));
    }

    [Fact]
    public async Task Recordings_are_listed_with_their_film_and_length()
    {
        string folder = Path.Combine(_home, "tapes"), recording = Path.Combine(folder, "Recordings", "Our Summer (1991).mkv");
        _ = new SettingsViewModel(Path.Combine(_home, "settings.json")) { Folder = folder };
        Assert.Equal(0, await RunAsync("recordings"));
        Assert.Contains("There are no recordings in", _output.ToString(), StringComparison.Ordinal);

        Assert.Equal(0, await RunAsync("add", "Our Summer 1991"));
        Directory.CreateDirectory(Path.GetDirectoryName(recording)!);
        File.WriteAllText(recording, "frames");
        File.WriteAllLines(Path.ChangeExtension(recording, ".frames.txt"), ["#tb 0: 1/90000", "0, 5400000, 5400000, 3003, 512, 0x0"]);
        File.WriteAllText(Path.ChangeExtension(recording, ".end.txt"), "you");
        _output.GetStringBuilder().Clear();
        Assert.Equal(0, await RunAsync("recordings", "--json"));

        using var recordings = JsonDocument.Parse(_output.ToString());
        JsonElement found = Assert.Single(recordings.RootElement.EnumerateArray());
        Assert.Equal((recording, 60.0, false), (found.GetProperty("path").GetString(), found.GetProperty("seconds").GetDouble(), found.GetProperty("isWhole").GetBoolean()));
        Assert.Equal(JsonValueKind.Number, found.GetProperty("tapeId").ValueKind);
    }

    [Fact]
    public async Task Stopping_nothing_says_so()
    {
        Assert.Equal(1, await RunAsync("stop"));
        Assert.Contains("Nothing is being recorded", _errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_tape_is_found_by_number_title_or_part_of_it()
    {
        Tape[] tapes = [new(1, "The Lion King", 1994), new(2, "Titanic", 1953), new(3, "Titanic", 1997), new(4, "1984", 1984)];
        Assert.Equal(1, CommandLine.Find(tapes, "the lion king").Id);
        Assert.Equal(1, CommandLine.Find(tapes, "lion").Id);
        Assert.Equal(3, CommandLine.Find(tapes, "Titanic (1997)").Id);
        Assert.Equal(2, CommandLine.Find(tapes, "2").Id);
        Assert.Equal(4, CommandLine.Find(tapes, "1984").Id);
        Assert.Contains("2 for Titanic (1953), 3 for", Assert.Throws<UsageException>(() => CommandLine.Find(tapes, "Titanic")).Message, StringComparison.Ordinal);
        Assert.Throws<UsageException>(() => CommandLine.Find(tapes, "Bambi"));
    }

    [Fact]
    public void Choices_for_one_command_are_not_saved()
    {
        string file = Path.Combine(_home, "settings.json");
        var settings = new SettingsViewModel(file) { Folder = "usual" };
        settings.UseOnce(now => now with { Folder = "once", MakeFiles = false });
        Assert.Equal("once", settings.Folder);
        Assert.Equal(("usual", true), (new SettingsViewModel(file).Folder, new SettingsViewModel(file).MakeFiles));
    }

    [Fact]
    public void A_finished_tape_is_marked_in_both_the_window_and_the_command_line()
    {
        string library = Path.Combine(_home, "library.db");
        using var window = new LibraryViewModel(library, "none.db");
        long id = window.Add("Our Summer 1991").Id;
        using var line = new LibraryViewModel(library, "none.db");
        var settings = new SettingsViewModel(Path.Combine(_home, "settings.json")) { Folder = _home };
        var here = new ConversionsViewModel(_home, settings, window);
        var there = new ConversionsViewModel(_home, settings, line);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        new ConversionStatus("Our Summer", id, now, now, false, TimeSpan.FromMinutes(1), [], [], [], true, null)
        {
            Report = new TapeReport("test", now, 100, 0, [], new Dictionary<string, string>(), string.Empty),
        }.Write(Path.Combine(_home, "conversions", "one.json"));

        there.Update();
        here.Update();
        Assert.All(new[] { window, line }, l => Assert.NotNull(Assert.Single(l.Everything).Tape.Recorded));
    }

    [Fact]
    public void A_recording_that_wants_the_card_gets_it_from_whoever_watches()
    {
        if (CaptureCard.IsInUse || CaptureCard.IsWatched)
        {
            return; // Someone is using Tapewright on this computer.
        }

        using (CaptureCard.Want())
        {
            Assert.True(CaptureCard.IsSpokenFor);
            Assert.Null(CaptureCard.TakeToWatch());
        }

        using IDisposable? watching = CaptureCard.TakeToWatch();
        Assert.NotNull(watching);
        Assert.True(CaptureCard.IsWatched);
    }

    private Task<int> RunAsync(params string[] args) => CommandLine.RunAsync(
        args.Length == 0 ? args : [.. args, "--home", _home, "--live", "tapewright-tests"], _output, _errors, isLive: false, CancellationToken.None);
}
