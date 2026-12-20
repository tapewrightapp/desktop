using System.Diagnostics;
using Tapewright.App.Conversions;
using Tapewright.App.Watching;
using Tapewright.Core;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.App.Live;

/// <summary>Why a recording could not start, in words for the user.</summary>
/// <param name="reason">A fixed word for it.</param>
/// <param name="card">The card that was going to be used, if it got that far.</param>
/// <param name="message">What to tell the user.</param>
internal sealed class RecordingProblem(string reason, string? card, string message) : Exception(message)
{
    public const string NoSpace = "noSpace", AlreadyRecording = "alreadyRecording", NothingArrived = "nothingArrived";

    public string Reason { get; } = reason;

    public string? Card { get; } = card;
}

/// <summary>A recording that has started. The window and the command line both start one this way.</summary>
/// <param name="Recorder">The program that records. It goes on if this one closes.</param>
/// <param name="Path">The recording.</param>
/// <param name="Card">The card it comes from, or null for a simulated tape.</param>
/// <param name="Encoding">Which codecs are used.</param>
internal sealed record NewRecording(Process Recorder, string Path, string? Card, EncodingOptions Encoding)
{
    /// <summary>Records a tape, and starts making its files if the user wants those. Returns once something is being recorded.</summary>
    /// <param name="conversions">Where files go, and what is made.</param>
    /// <param name="tape">The tape, if it is in the library.</param>
    /// <param name="name">What to call the files if it is not, or null for the date and time.</param>
    /// <param name="liveName">Where to follow the recording.</param>
    /// <param name="stopsByItself">Whether to stop when the tape ends.</param>
    /// <param name="maxMinutes">When to stop at the latest, or null for the usual limit.</param>
    /// <param name="simulatedSeconds">The length of a simulated tape, or 0 to use the card.</param>
    /// <exception cref="RecordingProblem">It could not start.</exception>
    public static async Task<NewRecording> StartAsync(
        ConversionsViewModel conversions, Tape? tape, string? name, string liveName, bool stopsByItself, int? maxMinutes = null, int simulatedSeconds = 0)
    {
        bool isSimulated = simulatedSeconds > 0;
        if (!isSimulated && conversions.SpaceProblem(tape?.Minutes ?? maxMinutes) is { } tooSmall)
        {
            throw new RecordingProblem(RecordingProblem.NoSpace, null, tooSmall);
        }

        // Another window may be showing the tape. It lets go of the card while this exists.
        using IDisposable? wanted = isSimulated ? null : CaptureCard.Want();
        CaptureProfile? source = null;
        if (!isSimulated)
        {
            for (int i = 0; i < 40 && CaptureCard.IsWatched; i++)
            {
                await Task.Delay(250);
            }

            if (CaptureCard.IsInUse)
            {
                throw Taken(null);
            }

            (source, _) = await CaptureSources.FindAsync(conversions.Settings.Watch.Source);
        }

        string free = conversions.FreeName(tape?.PlexName ?? name ?? $"Tape {DateTime.Now:yyyy-MM-dd HH.mm}");
        string recording = conversions.RecordingPath(free);
        EncodingOptions encoding = conversions.Settings.Encoding.For(RecorderLauncher.Ffmpeg.Current);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(recording)!);
        Process recorder = RecorderLauncher.StartRecording(liveName, source, recording, stopsByItself, encoding, maxMinutes, simulatedSeconds);
        for (int i = 0; i < 40 && !File.Exists(recording) && !recorder.HasExited; i++)
        {
            await Task.Delay(250);
        }

        if (!File.Exists(recording))
        {
            bool isTaken = recorder.HasExited && recorder.ExitCode == 3;
            recorder.Dispose();
            throw isTaken ? Taken(source?.VideoDevice) : new RecordingProblem(
                RecordingProblem.NothingArrived,
                source?.VideoDevice,
                "Nothing arrived from the capture card. Check that it is plugged in and that no other program is using it.");
        }

        if (conversions.Settings.Current.MakesFiles)
        {
            conversions.Start(recording, free, tape);
        }

        return new NewRecording(recorder, recording, source?.VideoDevice, encoding);
    }

    private static RecordingProblem Taken(string? card) =>
        new(RecordingProblem.AlreadyRecording, card, "Another recording is already using the capture card.");
}
