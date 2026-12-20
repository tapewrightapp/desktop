using System.Globalization;

namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments for an untouched, lossless recording.</summary>
/// <remarks>
/// Returns separate arguments, for <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/>,
/// so paths and device names never need quoting. Needs ffmpeg 5.1 or later.
/// </remarks>
public static class FfmpegCaptureArguments
{
    // ffmpeg would otherwise round timestamps to whole frames, hiding timing faults.
    private static readonly string[] KeepCardTiming =
        ["-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000"];

    /// <summary>Input arguments for a real capture card.</summary>
    public static IReadOnlyList<string> CardInput(CaptureProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return
        [
            "-f", "dshow",
            "-use_video_device_timestamps", "1", // Steadier than arrival times, and still shows lost frames.
            "-rtbufsize", "700M",
            "-video_size", $"{profile.Width}x{profile.Height}",
            "-framerate", profile.FrameRate,
            "-pixel_format", profile.PixelFormat,
            .. profile.Socket is { } pin ? ["-crossbar_video_input_pin_number", pin.ToString(CultureInfo.InvariantCulture)] : (string[])[],
            "-audio_buffer_size", "50",
            "-i", $"video={profile.VideoDevice}:audio={profile.AudioDevice}",
        ];
    }

    /// <summary>
    /// Records <paramref name="input"/> to <paramref name="outputPath"/>, logs every frame's timing
    /// to <paramref name="timingLogPath"/>, and sends small monitoring pictures to standard output.
    /// With addresses for them, also sends full pictures and sound for watching live.
    /// The card's settings, if given, are noted inside the recording. Every codec is lossless.
    /// </summary>
    public static IReadOnlyList<string> Build(
        IReadOnlyList<string> input,
        string outputPath,
        string timingLogPath,
        string? livePicture = null,
        string? liveSound = null,
        string? cardSettings = null,
        Conversion.LosslessVideo codec = Conversion.LosslessVideo.Recommended)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(timingLogPath);

        // MKV stays readable if recording is cut short; AVI may not.
        if (!string.Equals(Path.GetExtension(outputPath), ".mkv", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Recordings must be saved as .mkv.", nameof(outputPath));
        }

        // Deinterlaced only here, because screens show both halves of a frame at once.
        string[] live = livePicture is null || liveSound is null ? [] :
        [
            "-map", "0:v", "-fps_mode:v", "passthrough",
            "-filter:v", $"setfield=tff,yadif,scale={LiveFeed.Width}:{LiveFeed.Height},format=bgra",
            "-flush_packets", "1", "-f", "rawvideo", livePicture,
            "-map", "0:a", "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2",
            "-flush_packets", "1", "-f", "s16le", liveSound,
        ];

        return
        [
            "-hide_banner", "-nostats", "-loglevel", "warning",
            "-n", // Never overwrite an existing recording.
            .. input,

            // 1. The recording. No filters here, ever.
            "-map", "0:v", "-map", "0:a",
            .. KeepCardTiming,
            .. Conversion.EncodingOptions.Lossless(codec, forRecording: true),
            "-c:a", "pcm_s16le",
            .. cardSettings is null ? (string[])[] : ["-metadata", $"CAPTURE_SETTINGS={cardSettings}"],
            outputPath,

            // 2. One text line per frame and audio block, written as it happens.
            "-map", "0:v", "-map", "0:a",
            .. KeepCardTiming,
            "-filter:v", "scale=16:16", "-c:a", "pcm_s16le",
            "-flush_packets", "1", // Without this, lines arrive a minute late.
            "-f", "framecrc", timingLogPath,

            // 3. Small pictures for the signal monitor.
            "-map", "0:v",
            "-filter:v", $"fps={MonitorPicture.PerSecond},scale={MonitorPicture.Width}:{MonitorPicture.Height},format=gray",
            "-f", "rawvideo", "pipe:1",

            // 4. Copies for watching and listening, if wanted.
            .. live,
        ];
    }
}
