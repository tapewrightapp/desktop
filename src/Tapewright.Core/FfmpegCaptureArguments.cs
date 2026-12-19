namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments for an untouched, lossless recording.</summary>
public static class FfmpegCaptureArguments
{
    /// <remarks>
    /// Returns separate arguments, for <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/>,
    /// so paths and device names never need quoting.
    /// </remarks>
    public static IReadOnlyList<string> Build(CaptureProfile profile, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        // MKV stays readable if recording is cut short; AVI may not.
        if (!string.Equals(Path.GetExtension(outputPath), ".mkv", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Recordings must be saved as .mkv.", nameof(outputPath));
        }

        return
        [
            "-hide_banner",
            "-n", // Never overwrite an existing recording.
            "-f", "dshow",
            "-rtbufsize", "700M",
            "-video_size", $"{profile.Width}x{profile.Height}",
            "-framerate", profile.FrameRate,
            "-pixel_format", "yuyv422",
            "-audio_buffer_size", "50",
            "-i", $"video={profile.VideoDevice}:audio={profile.AudioDevice}",
            "-map", "0",
            "-fps_mode", "passthrough", // Keep the card's timing; never invent or hide frames.
            "-c:v", "utvideo",
            "-pred", "median",
            "-pix_fmt", "yuv422p",
            "-c:a", "pcm_s16le",
            outputPath,
        ];
    }
}
