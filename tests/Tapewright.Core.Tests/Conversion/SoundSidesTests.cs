using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class SoundSidesTests
{
    [Fact]
    public void A_side_that_drops_out_is_found_even_across_a_quiet_moment()
    {
        var levels = Enumerable.Repeat((-20.0, -24.0), 100).ToList();
        for (int i = 30; i < 50; i++)
        {
            levels[i] = i == 40 ? (-80, -80) : (-70, -20);
        }

        levels[70] = (-20, -90); // One second could be an effect in the film.
        Assert.Equal([new(TimeSpan.FromSeconds(30), "No sound on the left for 20 seconds")], SoundSides.Find(levels, 0, 100));
        Assert.Empty(SoundSides.Find(levels, 50, 100));
    }

    [Fact]
    public void A_side_that_is_always_quieter_is_mentioned_once()
    {
        Assert.Equal("The right side is 14 dB quieter through most of the tape", Assert.Single(SoundSides.Find([.. Enumerable.Repeat((-20.0, -34.0), 200)], 0, 200)).Text);
        Assert.Empty(SoundSides.Find([.. Enumerable.Repeat((-20.0, -27.0), 200)], 0, 200));
    }

    [Fact]
    public void Reads_the_levels_of_both_sides() => Assert.Equal(
        [(-20.5, -100)],
        SoundSides.Read(["frame:0    pts:0", "lavfi.astats.1.RMS_level=-20.5", "lavfi.astats.2.RMS_level=-inf"]));
}
