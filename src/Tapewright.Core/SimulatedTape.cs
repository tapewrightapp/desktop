namespace Tapewright.Core;

/// <summary>Faults a simulated tape can have. Combine them freely.</summary>
[Flags]
public enum TapeFaults
{
    /// <summary>A perfect tape.</summary>
    None = 0,

    /// <summary>Three frames vanish after about four seconds.</summary>
    MissingFrames = 1,

    /// <summary>The picture freezes for ten frames after about seven seconds.</summary>
    RepeatedFrames = 2,

    /// <summary>Half a second of sound vanishes after five seconds.</summary>
    SoundGap = 4,

    /// <summary>The sound clock runs 0.1% slow.</summary>
    SoundDrift = 8,
}

/// <summary>A generated tape, so the recorder can be tested without a VCR.</summary>
public static class SimulatedTape
{
    /// <summary>Returns ffmpeg input arguments that play an earlier recording as if it were a tape, then a VCR's blue screen.</summary>
    public static IReadOnlyList<string> Replay(string recording)
    {
        return
        [
            "-re", "-f", "lavfi", "-i",
            $"movie={FilterPath.Escape(Path.GetFullPath(recording))}:s=dv+da[tape][sound];[tape]fps=30000/1001,format=yuyv422[picture];" +
            "color=0x00007A:size=720x480:rate=30000/1001,format=yuyv422[blue];[picture][blue]concat=n=2:v=1:a=0[out0];" +
            "[sound]aresample=48000,aformat=channel_layouts=stereo,apad[out1]",
        ];
    }

    /// <summary>Returns ffmpeg input arguments for a moving picture, then a VCR's blue screen.</summary>
    public static IReadOnlyList<string> Input(int pictureSeconds, TapeFaults faults = TapeFaults.None)
    {
        // The order matters: "fps" fills the hole left for the freeze, so it must come before
        // the frames that should stay missing.
        string picture = "", sound = "";
        picture += faults.HasFlag(TapeFaults.RepeatedFrames)
            ? ",select='not(between(n,210,219))',fps=30000/1001" : "";
        picture += faults.HasFlag(TapeFaults.MissingFrames) ? ",select='not(between(n,120,122))'" : "";
        sound += faults.HasFlag(TapeFaults.SoundGap) ? ",aselect='not(between(t,5,5.5))'" : "";
        sound += faults.HasFlag(TapeFaults.SoundDrift) ? ",asetpts=PTS*1.001" : "";

        return
        [
            "-re", "-f", "lavfi", "-i",
            $"testsrc2=size=720x480:rate=30000/1001:duration={pictureSeconds},format=yuyv422[picture];" +
            "color=0x00007A:size=720x480:rate=30000/1001,format=yuyv422[blue];" +
            $"[picture][blue]concat=n=2:v=1:a=0{picture}[out0];" +
            // The pitch wanders, because a steady tone sounds the same a moment earlier or later. Then nobody can tell whether it is in sync.
            $"aevalsrc=0.0125*sin(2*PI*440*t+900*sin(t/2)):s=48000,aformat=channel_layouts=stereo{sound}[out1]",
        ];
    }
}
