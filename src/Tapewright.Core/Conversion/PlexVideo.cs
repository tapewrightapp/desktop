namespace Tapewright.Core.Conversion;

/// <summary>How the picture of a viewing copy is made.</summary>
public static class PlexVideo
{
    /// <summary>Part of the picture that viewing copies keep: no black edges, and no noise at the bottom.</summary>
    public const string Crop = "crop=700:474:10:0";

    /// <summary>Calms tape noise without softening lines.</summary>
    public const string CalmNoise = "hqdn3d=2:3:4:6";

    /// <summary>
    /// "decimate" assumes that no frame is ever missing, so each lost frame would move the picture ahead
    /// of the sound. This counts from the first frame, gives every frame a place on a steady clock, and
    /// repeats a frame where one is missing. It moves only when a frame is most of a place off, so small
    /// timing errors do nothing.
    /// </summary>
    public const string FillGaps =
        "setpts='st(2,if(eq(N,0),T*30000/1001,ld(2)));st(1,T*30000/1001-mod(ld(2),1)-ld(0)-1);" +
        "st(0,if(eq(N,0),floor(ld(2)),ld(0)+1+if(gt(abs(ld(1)),0.75),round(ld(1)),0)));" +
        "ld(0)*1001/30000/TB',fps=30000/1001";

    /// <summary>
    /// Rebuilds the original 24 film frames a second, crops, and calms tape noise without softening lines.
    /// </summary>
    /// <remarks>"decimate" gives every film frame one place too late, so this moves them back.</remarks>
    private const string Film = Whole + ",decimate,setpts=PTS-1001/24000/TB";

    /// <summary>
    /// For when the usual way fails its check. Goes strictly by the clock, so it cannot drift, but
    /// movement can be a little less smooth.
    /// </summary>
    private const string ByTheClock = Whole + ",fps=24000/1001";

    private const string Whole = FillGaps + ",setfield=tff,fieldmatch=order=tff:combmatch=full,yadif=deint=interlaced";

    private static readonly EncodingOptions Tested = new();

    /// <summary>Returns the filters that make a copy's picture.</summary>
    /// <param name="extras">What to do to it.</param>
    /// <param name="byTheClock">For when the usual way fails its check.</param>
    /// <param name="encoding">How to do it, or null for the tested way.</param>
    public static string Picture(Extras extras, bool byTheClock = false, EncodingOptions? encoding = null) => string.Join(',', new[]
    {
        !extras.HasFlag(Extras.Film) ? $"{FillGaps},setfield=tff,{(encoding ?? Tested).DeinterlaceFilter()}" : byTheClock ? ByTheClock : Film,
        extras.HasFlag(Extras.Crop) ? (encoding ?? Tested).Crop : null,
        extras.HasFlag(Extras.CleanUp) ? (encoding ?? Tested).Denoise : null,
        $"setsar=10/11,setparams=range=tv:color_primaries=smpte170m:color_trc=smpte170m:colorspace=smpte170m,format={(encoding ?? Tested).PixelFormat}",
    }.OfType<string>());

    /// <summary>Returns frames a second, as ffmpeg writes it.</summary>
    public static string Rate(Extras extras) => extras.HasFlag(Extras.Film) ? "24000/1001" : "60000/1001";
}
