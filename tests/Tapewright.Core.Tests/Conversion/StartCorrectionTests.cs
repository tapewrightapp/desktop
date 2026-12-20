using Tapewright.Core.Conversion;
using static Tapewright.Core.Conversion.StartCorrection;

namespace Tapewright.Core.Tests.Conversion;

public sealed class StartCorrectionTests
{
    private const ViewingCopies Both = ViewingCopies.WholeTape | ViewingCopies.MovieOnly;

    [Fact]
    public void The_copy_with_the_previews_can_give_any_start()
    {
        IReadOnlyList<Target>? targets = PlanFor(Both, 100, ("whole", 0), ("movie", 620), ("large", 0));
        Assert.Equal([new("movie", "whole", true), new("whole", "whole", false), new("large", "large", false)], targets);
    }

    [Fact]
    public void A_copy_with_only_the_movie_can_only_get_shorter()
    {
        Assert.Equal([new("movie", "movie", true)], PlanFor(ViewingCopies.MovieOnly, 630, ("movie", 620)));
        Assert.Null(PlanFor(ViewingCopies.MovieOnly, 600, ("movie", 620)));
        Assert.Null(PlanFor(ViewingCopies.MovieOnly, 630, ("movie", 620), ("large", 640)));
    }

    [Fact]
    public void Copies_that_are_gone_are_not_made_again_for_a_chapter_mark() =>
        Assert.Equal([new("large", "large", false)], PlanFor(ViewingCopies.WholeTape, 100, ("large", 0)));

    [Fact]
    public void A_cut_is_proved_packet_by_packet()
    {
        Packet[] source = [new(0, 0, "a"), new(1, 0, "x"), new(0, 1, "b"), new(1, 1, "y"), new(0, 2, "c"), new(1, 2, "z")];
        Packet[] cut = [new(0, 0, "b"), new(1, 0, "y"), new(0, 1, "c"), new(1, 1, "z")];

        Assert.Equal(1, CutOff(source, cut));
        Assert.Equal(0, CutOff(source, source));
        Assert.Null(CutOff(source, [.. cut[..3], new(1, 1, "other")])); // Damaged.
        Assert.Null(CutOff(source, [cut[0], new(1, 0.1, "y"), cut[2], new(1, 1.1, "z")])); // The sound moved.
        Assert.Null(CutOff(source, [cut[0], cut[2]])); // No sound.
    }

    [Fact]
    public void Reads_packets_with_their_own_clocks()
    {
        IReadOnlyList<Packet> packets = Packet.Read(["#tb 0: 1/24000", "#tb 1: 1/48000", "0,  0, 24024, 1001, 50, 0x1234", "1, 48000, 48000, 1024, 9, 0xabcd, F=0x0"]);
        Assert.Equal([new(0, 1.001, "50 0x1234"), new(1, 1, "9 0xabcd")], packets);
    }

    private static IReadOnlyList<Target>? PlanFor(ViewingCopies copies, double start, params (string Path, double Start)[] files) =>
        Plan(copies, TimeSpan.FromSeconds(start), files.ToDictionary(f => f.Path, f => TimeSpan.FromSeconds(f.Start)), "whole", "movie", "large");
}
