using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tapewright.Cli;

/// <summary>Writes for people, or with --json for other programs. Then only the result goes to the normal output.</summary>
internal sealed class Screen(bool isJson, TextWriter output, TextWriter errors, bool isLive)
{
    private static readonly TimeSpan Between = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly TextWriter _talk = isJson ? errors : output;
    private int _width;
    private long _shown;

    public void Say(string line)
    {
        EndProgress();
        _talk.WriteLine(Plain(line));
    }

    public void Complain(string line)
    {
        EndProgress();
        errors.WriteLine(Plain(line));
    }

    /// <summary>Shows how it is going, on one line that changes. In a log file it adds a line once a minute instead.</summary>
    public void Progress(string line)
    {
        line = Plain(line);
        if (isLive)
        {
            _talk.Write('\r' + line.PadRight(_width));
            _width = line.Length;
        }
        else if (_shown == 0 || Stopwatch.GetElapsedTime(_shown) > Between)
        {
            _shown = Stopwatch.GetTimestamp();
            _talk.WriteLine(line);
        }
    }

    /// <summary>Gives the result to a program that asked for it.</summary>
    public void Result(object result)
    {
        EndProgress();
        if (isJson)
        {
            output.WriteLine(JsonSerializer.Serialize(result, Format));
        }
    }

    private void EndProgress()
    {
        if (_width > 0)
        {
            _talk.WriteLine();
            _width = 0;
        }
    }

    // Older consoles cannot show these.
    private static string Plain(string text) => text.Replace("…", "...", StringComparison.Ordinal).Replace(" · ", ", ", StringComparison.Ordinal).Replace('–', '-').Replace('×', 'x');
}
