using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests;

public sealed class FilterPathTests
{
    [Theory]
    [InlineData(@"C:\a\b.txt", @"C\\:/a/b.txt")]
    [InlineData("Simba's Pride", @"Simba\\\'s Pride")]
    [InlineData("a, b; [c]", @"a\, b\; \[c\]")]
    public void Film_titles_survive_ffmpegs_filters(string path, string expected) => Assert.Equal(expected, FilterPath.Escape(path));

    [Theory]
    [InlineData("Stream map '' matches no streams.", "both video and audio")]
    [InlineData("EBML header parsing failed\nInvalid data found when processing input", "cannot be read")]
    [InlineData("av_interleaved_write_frame(): No space left on device", "disk is full")]
    public void Common_problems_are_explained(string problem, string expected) => Assert.Contains(expected, Ffmpeg.Explain(problem), StringComparison.Ordinal);
}
