namespace Tapewright.Core.Conversion;

/// <summary>Everything a conversion does beyond the plainest copy. All of it can be switched off.</summary>
[Flags]
public enum Extras
{
    None = 0,

    /// <summary>Keeps a lossless master, checked frame by frame.</summary>
    Master = 1,

    /// <summary>Leaves out the blank ends of the tape.</summary>
    TrimEnds = 2,

    /// <summary>Compares picture and sound with the tape, and corrects the copy if needed.</summary>
    CheckTiming = 4,

    /// <summary>Calms tape noise.</summary>
    CleanUp = 8,

    /// <summary>Cuts off the black edges and the noise at the bottom.</summary>
    Crop = 16,

    /// <summary>Rebuilds the 24 film frames a second of a movie. Copies of camcorder tapes and television, which are recognised, have 59.94. Without it, all do.</summary>
    Film = 32,

    /// <summary>Makes an upscaled copy as well.</summary>
    Upscale = 64,

    /// <summary>
    /// Cuts the upscaled copy to the shape of a widescreen TV. Nothing is stretched, but a quarter of a 4:3
    /// picture is lost, so this is not part of <see cref="All"/>.
    /// </summary>
    FillWidescreen = 128,

    /// <summary>Everything that loses nothing.</summary>
    All = Master | TrimEnds | CheckTiming | CleanUp | Crop | Film | Upscale,
}
