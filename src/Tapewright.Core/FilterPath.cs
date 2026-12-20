namespace Tapewright.Core;

/// <summary>Writes file names the way ffmpeg's filters need them.</summary>
public static class FilterPath
{
    /// <summary>Returns a path for use as a filter's option. Film titles hold apostrophes, commas and brackets, which mean something to filters.</summary>
    public static string Escape(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // ffmpeg reads it twice: as part of a list of filters, and as an option of one of them.
        string option = path.Replace('\\', '/').Replace("'", @"\'", StringComparison.Ordinal).Replace(":", @"\:", StringComparison.Ordinal);
        return string.Concat(option.Select(c => @"\'[],;".Contains(c, StringComparison.Ordinal) ? @"\" + c : c.ToString()));
    }
}
