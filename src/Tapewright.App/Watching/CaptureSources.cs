using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Which devices to use. Null means that the app chooses.</summary>
public sealed record SourceChoice
{
    public string? Video { get; init; }

    public string? Sound { get; init; }

    /// <summary>Gets the pin of the socket to use, or null to leave the card as it is.</summary>
    public int? Socket { get; init; }
}

/// <summary>Finds the devices to use.</summary>
internal static class CaptureSources
{
    /// <summary>Returns what to ask the chosen devices for. Throws, with words for the user, if they cannot be used.</summary>
    public static async Task<(CaptureProfile Profile, CardModes Modes)> FindAsync(SourceChoice choice)
    {
        IReadOnlyList<CaptureDevice> videos = CaptureDevices.Video(), sounds = CaptureDevices.Sound();
        CaptureDevice video = PickVideo(videos, choice.Video, d => CaptureDevices.Ask(d.Id)?.Standard is not null)
            ?? throw new InvalidOperationException(choice.Video is not null
                ? "The chosen video source is not connected. Plug it in, or choose another under Source."
                : "No capture card was found. Plug it in, or choose a video source under Source.");
        CaptureDevice sound = PickSound(sounds, choice.Sound, video)
            ?? throw new InvalidOperationException(choice.Sound is not null
                ? "The chosen sound source is not connected. Plug it in, or choose another under Source."
                : $"No sound source belongs to {video.Name}. Choose one under Source.");
        string ffmpeg = RecorderLauncher.Ffmpeg.Find() ?? throw new InvalidOperationException("FFmpeg is missing. Set it up below first.");
        CardModes modes = await CardModes.AskAsync(ffmpeg, video.Id);
        string format = modes.PixelFormat
            ?? throw new InvalidOperationException($"{video.Name} does not offer a 720 × 480 picture at 29.97 frames a second, which NTSC tapes need.");
        int? socket = modes.Sockets.Any(s => s.Pin == choice.Socket) ? choice.Socket : null;
        return (CaptureProfile.GvUsb2Ntsc with { VideoDevice = video.Id, AudioDevice = sound.Id, PixelFormat = format, Socket = socket }, modes);
    }

    internal static CaptureDevice? PickVideo(IReadOnlyList<CaptureDevice> all, string? wanted, Func<CaptureDevice, bool> isForTapes) =>
        wanted is not null ? all.FirstOrDefault(d => d.Id == wanted)
            : all.FirstOrDefault(d => d.Id == CaptureProfile.GvUsb2Ntsc.VideoDevice) ?? all.FirstOrDefault(isForTapes);

    /// <summary>Without a choice, uses the sound device whose name starts like the card's.</summary>
    internal static CaptureDevice? PickSound(IReadOnlyList<CaptureDevice> all, string? wanted, CaptureDevice video) =>
        wanted is not null ? all.FirstOrDefault(d => d.Id == wanted)
            : all.Select(d => (Device: d, Same: d.Name.Zip(video.Name).TakeWhile(p => p.First == p.Second).Count()))
                .Where(d => d.Same >= 4).OrderByDescending(d => d.Same).FirstOrDefault().Device;
}
