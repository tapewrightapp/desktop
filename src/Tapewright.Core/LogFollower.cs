using System.Text;

namespace Tapewright.Core;

/// <summary>Reads new lines from a log that another program is still writing.</summary>
/// <remarks>Reading a file, unlike a pipe, can never make the program writing it wait.</remarks>
public sealed class LogFollower(string path) : IDisposable
{
    private readonly byte[] _buffer = new byte[64 * 1024];
    private readonly StringBuilder _unfinished = new();
    private FileStream? _file;

    /// <summary>Returns the complete lines written since last time. A half-written line waits its turn.</summary>
    public IReadOnlyList<string> ReadNew()
    {
        if (_file is null)
        {
            if (!File.Exists(path))
            {
                return [];
            }

            _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        var lines = new List<string>();
        for (int read; (read = _file.Read(_buffer)) > 0;)
        {
            foreach (char c in Encoding.ASCII.GetString(_buffer, 0, read))
            {
                if (c == '\n')
                {
                    lines.Add(_unfinished.ToString());
                    _unfinished.Clear();
                }
                else if (c != '\r')
                {
                    _unfinished.Append(c);
                }
            }
        }

        return lines;
    }

    /// <inheritdoc/>
    public void Dispose() => _file?.Dispose();
}
