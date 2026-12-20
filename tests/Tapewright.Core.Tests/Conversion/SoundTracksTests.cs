using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class SoundTracksTests
{
    private static readonly TrackLevels Stereo = new(-25, -45, -60, -71), OneSide = new(-25, -79, -60, -73), Linear = new(-25, -75, -65, -61), Quiet = new(-60, -90, -90, -90);

    [Fact]
    public void A_stretch_of_mono_is_found_even_across_quiet_and_odd_seconds()
    {
        TrackLevels[] levels = [.. Enumerable.Repeat(Stereo, 100)];
        levels.AsSpan(30, 45).Fill(Linear);
        (levels[40], levels[50], levels[51]) = (Quiet, Stereo, Stereo);
        levels.AsSpan(90, 5).Fill(OneSide); // Too short to mention.

        (SoundTrack track, IReadOnlyList<Moment> moments) = SoundTracks.Find(levels, 0, 100);

        Assert.Equal(SoundTrack.Stereo, track);
        Assert.Equal([new(TimeSpan.FromSeconds(30), "The sound falls from stereo to mono for 45 seconds")], moments);
    }

    [Fact]
    public void The_usual_track_is_named()
    {
        Assert.Equal(SoundTrack.Linear, SoundTracks.Find([.. Enumerable.Repeat(Linear, 60)], 0, 60).Track);
        Assert.Equal(SoundTrack.SameOnBoth, SoundTracks.Find([.. Enumerable.Repeat(OneSide, 60)], 0, 60).Track);
        Assert.Equal(SoundTrack.Unknown, SoundTracks.Find([.. Enumerable.Repeat(Quiet, 60)], 0, 60).Track);
        Assert.Equal(SoundTrack.Unknown, SoundTracks.Find([], 0, 60).Track);
    }

    [Fact]
    public void Reads_what_the_filter_writes() => Assert.Equal(
        [new TrackLevels(-30, -120, -60.5, -70)],
        SoundTracks.Read(["frame:0    pts:0", .. new[] { "-20", "-20", "-30", "-inf", "-60.5", "-70" }.Select((l, i) => $"lavfi.astats.{i + 1}.RMS_level={l}")]));
}
