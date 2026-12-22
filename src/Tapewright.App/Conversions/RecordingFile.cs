using System.Globalization;
using System.Text;

namespace Tapewright.App.Conversions;

/// <summary>Why a recording stopped, as the recorder noted it beside the file.</summary>
public enum RecordingEnd
{
    /// <summary>Recorded before Tapewright kept a note, or still being recorded.</summary>
    Unknown,
    Tape,
    You,
    Limit,
    Disk,
    Card,
    Unexpected,
}

/// <summary>What the files beside a recording say about it.</summary>
internal static class RecordingFile
{
    /// <summary>The files the recorder leaves, which go wherever the recording goes.</summary>
    internal static readonly string[] Companions = [".frames.txt", ".end.txt", ".log", ".errors.log"];

    /// <summary>Gets a value indicating whether a video is a Tapewright recording. The recorder always leaves its timing log.</summary>
    public static bool IsRecording(string path) => File.Exists(Path.ChangeExtension(path, ".frames.txt"));

    public static RecordingEnd EndOf(string recording)
    {
        try
        {
            string note = Path.ChangeExtension(recording, ".end.txt");
            return File.Exists(note) && Enum.TryParse(File.ReadAllText(note).Trim(), ignoreCase: true, out RecordingEnd end) ? end : RecordingEnd.Unknown;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return RecordingEnd.Unknown;
        }
    }

    /// <summary>Returns how long a recording is, from the last picture in its timing log. Reads only the end of the log.</summary>
    public static TimeSpan? LengthOf(string recording)
    {
        try
        {
            string log = Path.ChangeExtension(recording, ".frames.txt");
            if (!File.Exists(log))
            {
                return null;
            }

            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string head = Read(stream, 0, 1024);
            long ticks = 90000;
            foreach (string line in head.Split('\n'))
            {
                // "#tb 0: 1/90000" is the time base of the video.
                if (line.StartsWith("#tb 0: 1/", StringComparison.Ordinal) && long.TryParse(line[9..].Trim(), CultureInfo.InvariantCulture, out long found) && found > 0)
                {
                    ticks = found;
                }
            }

            string tail = Read(stream, Math.Max(0, stream.Length - 8192), 8192);
            foreach (string line in tail.Split('\n').Reverse())
            {
                string[] fields = line.Split(',');
                if (fields.Length > 2 && fields[0].Trim() == "0" && long.TryParse(fields[1].Trim(), CultureInfo.InvariantCulture, out long pts))
                {
                    return TimeSpan.FromSeconds((double)pts / ticks);
                }
            }

            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Gives a recording and the files beside it a new name. Returns the new path.</summary>
    public static string Rename(string recording, string name)
    {
        string folder = Path.GetDirectoryName(recording)!, old = Path.GetFileNameWithoutExtension(recording);
        string renamed = Path.Combine(folder, name + ".mkv");
        File.Move(recording, renamed);
        foreach (string end in Companions.Where(e => File.Exists(Path.Combine(folder, old + e))))
        {
            File.Move(Path.Combine(folder, old + end), Path.Combine(folder, name + end));
        }

        return renamed;
    }

    private static string Read(FileStream stream, long from, int most)
    {
        byte[] bytes = new byte[Math.Min(most, Math.Max(0, stream.Length - from))];
        stream.Position = from;
        stream.ReadExactly(bytes);
        return Encoding.ASCII.GetString(bytes);
    }
}
