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
            "-pixel_format", "yuyv422",
            "-audio_buffer_size", "50",
            "-i", $"video={profile.VideoDevice}:audio={profile.AudioDevice}",
        ];
    }

    /// <summary>A generated tape: a moving test picture, then a VCR's blue screen.</summary>
    public static IReadOnlyList<string> SimulatedInput(int pictureSeconds) =>
    [
        "-re", "-f", "lavfi", "-i",
        $"testsrc2=size=720x480:rate=30000/1001:duration={pictureSeconds},format=yuyv422[picture];" +
        "color=0x00007A:size=720x480:rate=30000/1001,format=yuyv422[blue];" +
        "[picture][blue]concat=n=2:v=1:a=0[out0];" +
        "sine=frequency=440:sample_rate=48000,aformat=channel_layouts=stereo[out1]",
    ];

    /// <summary>
    /// Records <paramref name="input"/> to <paramref name="outputPath"/>, logs every frame's timing
    /// to <paramref name="timingLogPath"/>, and sends small monitoring pictures to standard output.
    /// </summary>
    public static IReadOnlyList<string> Build(
        IReadOnlyList<string> input, string outputPath, string timingLogPath)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(timingLogPath);

        // MKV stays readable if recording is cut short; AVI may not.
        if (!string.Equals(Path.GetExtension(outputPath), ".mkv", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Recordings must be saved as .mkv.", nameof(outputPath));
        }

        return
        [
            "-hide_banner", "-nostats", "-loglevel", "warning",
            "-n", // Never overwrite an existing recording.
            .. input,

            // 1. The recording. No filters here, ever.
            "-map", "0:v", "-map", "0:a",
            .. KeepCardTiming,
            "-c:v", "utvideo", "-pred", "median", "-pix_fmt", "yuv422p",
            "-c:a", "pcm_s16le",
            outputPath,

            // 2. One text line per frame and audio block, written as it happens.
            "-map", "0:v", "-map", "0:a",
            .. KeepCardTiming,
            "-filter:v", "scale=16:16", "-c:a", "pcm_s16le",
            "-f", "framecrc", timingLogPath,

            // 3. Small pictures for the signal monitor.
            "-map", "0:v",
            "-filter:v", $"fps={MonitorPicture.PerSecond},scale={MonitorPicture.Width}:{MonitorPicture.Height},format=gray",
            "-f", "rawvideo", "pipe:1",
        ];
    }
}
