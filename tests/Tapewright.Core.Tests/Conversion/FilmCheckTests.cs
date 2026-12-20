using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class FilmCheckTests
{
    [Theory]
    [InlineData(300, 0, false)]
    [InlineData(300, 15, true)]
    [InlineData(120, 3, true)]
    [InlineData(0, 0, null)] // A still picture, or no picture.
    public void Film_repeats_fields_and_video_does_not(int moving, int repeated, bool? film)
    {
        IEnumerable<string> lines = Enumerable.Range(0, 300).SelectMany(n => new[]
        {
            $"frame:{n}    pts:{n}",
            $"lavfi.idet.repeated.current_frame={(n < repeated ? "top" : "neither")}",
            $"lavfi.idet.single.current_frame={(n < moving ? "tff" : "undetermined")}",
        });
        Assert.Equal(film, FilmCheck.IsFilm(lines));
    }

    [Fact]
    public void Only_a_clear_vote_makes_a_tape_video()
    {
        Assert.True(FilmCheck.IsVideo([false, false, false, null, null, true]));
        Assert.False(FilmCheck.IsVideo([false, false, true, null]));
        Assert.False(FilmCheck.IsVideo([false, false, null, null])); // Too few to be sure.
        Assert.False(FilmCheck.IsVideo([true, true, true]));
    }
}
