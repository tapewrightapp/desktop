using System.Globalization;

namespace Tapewright.Cli;

/// <summary>The command was not understood.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>What was typed after the program's name.</summary>
internal sealed class Options
{
    // Every command takes these. The last three keep tests away from the user's own files.
    private static readonly string[] Everywhere = ["--json", "--help", "--home=", "--library=", "--live="];

    private static readonly Dictionary<string, string[]> Commands = new()
    {
        ["record"] =
        [
            "--tape=", "--name=", "--folder=", "--max-minutes=", "--until-stopped", "--record-only", "--no-wait", "--detach",
            "--video=", "--sound=", "--socket=", "--simulate=",
        ],
        ["stop"] = [],
        ["status"] = [],
        ["convert"] = ["--tape=", "--name=", "--folder=", "--no-wait"],
        ["check"] = ["--no-wait"],
        ["tapes"] = [],
        ["recordings"] = [],
        ["add"] = [],
        ["devices"] = [],
        ["setup"] = ["--download"],
        ["help"] = [],
        ["version"] = [],
    };

    private readonly Dictionary<string, string> _given;

    private Options(string command, string? word, Dictionary<string, string> given) => (Command, Word, _given) = (command, word, given);

    public string Command { get; }

    /// <summary>Gets what the command is about, such as a file.</summary>
    public string? Word { get; }

    public static Options Parse(IReadOnlyList<string> args)
    {
        string command = args.Count == 0 ? "help" : args[0] switch
        {
            "--help" or "-h" or "-?" or "/?" => "help",
            "--version" or "-v" => "version",
            string typed => typed.ToLowerInvariant(),
        };
        if (!Commands.TryGetValue(command, out string[]? own))
        {
            throw new UsageException($"There is no command \"{args[0]}\".");
        }

        string? word = null;
        var given = new Dictionary<string, string>();
        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                word = word is null ? arg : throw new UsageException($"\"{arg}\" was not expected. Put quotes around a name with spaces.");
                continue;
            }

            string[] parts = arg.Split('=', 2);
            string name = parts[0];
            if (own.Contains(name) || Everywhere.Contains(name))
            {
                given[name] = parts.Length == 1 ? string.Empty : throw new UsageException($"{name} takes no value.");
            }
            else if (own.Contains(name + "=") || Everywhere.Contains(name + "="))
            {
                string? value = parts.Length == 2 ? parts[1] : i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
                given[name] = string.IsNullOrWhiteSpace(value) ? throw new UsageException($"{name} needs a value.") : value;
            }
            else
            {
                throw new UsageException($"\"{command}\" has no option {name}.");
            }
        }

        bool needsWord = command is "convert" or "check" or "add";
        if (needsWord && word is null && !given.ContainsKey("--help"))
        {
            throw new UsageException(command == "add" ? "Say which film to add." : $"Say which file to {command}.");
        }

        if (word is not null && !needsWord && command != "help")
        {
            throw new UsageException($"\"{word}\" was not expected.");
        }

        if (given.ContainsKey("--tape") && given.ContainsKey("--name"))
        {
            throw new UsageException("Use either --tape or --name. A tape from the library already has a name.");
        }

        return new Options(command, word, given);
    }

    public bool Has(string name) => _given.ContainsKey(name);

    public string? Text(string name) => _given.GetValueOrDefault(name);

    /// <summary>Returns a whole number of at least <paramref name="least"/>, or null if the option was not given.</summary>
    public int? Number(string name, int least) =>
        Text(name) is not { } text ? null
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= least ? number
            : throw new UsageException($"{name} needs a whole number of at least {least}, not \"{text}\".");
}
