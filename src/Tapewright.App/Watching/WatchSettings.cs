using System.Text.Json.Serialization;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>How large the picture is in the Watch window.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PictureSize>))]
public enum PictureSize
{
    /// <summary>As large as fits, in the right shape.</summary>
    Fit,

    /// <summary>Fills the window without stretching, and cuts off what does not fit.</summary>
    Fill,

    /// <summary>One pixel of the card is one pixel of the screen.</summary>
    Original,

    /// <summary>One pixel of the card is four pixels of the screen.</summary>
    Double,
}

/// <summary>How the user likes to watch.</summary>
public sealed record WatchSettings
{
    public PictureSize Size { get; set; } = PictureSize.Fit;

    /// <summary>Gets a value indicating whether to leave out the black edges and the noise at the bottom.</summary>
    public bool HideEdges { get; set; } = true;

    /// <summary>Gets a value indicating whether to show the tape's own lines, instead of 59.94 whole pictures a second.</summary>
    public bool OriginalLines { get; set; }

    /// <summary>Gets a value indicating whether to draw dark lines, as an old television has.</summary>
    public bool ScanLines { get; set; }

    /// <summary>Gets how much to clean up the picture. A recording in progress is always shown as it is.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<LiveCleanUp>))]
    public LiveCleanUp CleanUp { get; set; }

    /// <summary>Gets a value indicating whether to show how well playing goes.</summary>
    public bool ShowPerformance { get; set; }

    /// <summary>Gets a value indicating whether the card's picture appears when the app opens.</summary>
    public bool PlayAtStart { get; set; } = true;

    /// <summary>Gets which devices to use.</summary>
    public SourceChoice Source { get; set; } = new();

    public bool OnTop { get; set; }

    /// <summary>Gets a value indicating whether the sound is off. The volume is kept for when it comes back.</summary>
    public bool IsMuted { get; set; }

    /// <summary>Gets how loud it is, from 0 to 100.</summary>
    public double Volume { get; set; } = 100;

    /// <summary>Gets how much later the picture is shown, in milliseconds, for speakers or TVs with a delay of their own.</summary>
    public double PictureDelay { get; set; }
}
