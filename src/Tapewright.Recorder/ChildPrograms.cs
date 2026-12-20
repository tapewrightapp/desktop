using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tapewright.Recorder;

/// <summary>Makes Windows end every program this one started, however this one ends.</summary>
internal static partial class ChildPrograms
{
    private const int ExtendedLimits = 9;
    private const uint KillOnClose = 0x2000;

    /// <summary>Call before starting any. What they inherit lasts until this program ends.</summary>
    public static void EndWithThisOne()
    {
        // Never closed on purpose: Windows closes it when this program ends, and that ends the others.
        nint job = CreateJobObjectW(0, 0);
        var limits = new Limits { Basic = new BasicLimits { Flags = KillOnClose } };
        if (job == 0 || !SetInformationJobObject(job, ExtendedLimits, in limits, Marshal.SizeOf<Limits>())
            || !AssignProcessToJobObject(job, Process.GetCurrentProcess().Handle))
        {
            Console.Error.WriteLine($"ffmpeg may go on if this program is stopped. {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint CreateJobObjectW(nint security, nint name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int kind, in Limits limits, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long ProcessTime;
        public long JobTime;
        public uint Flags;
        public nuint LeastMemory;
        public nuint MostMemory;
        public uint MostPrograms;
        public nuint Processors;
        public uint Priority;
        public uint Scheduling;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public BasicLimits Basic;
        public ulong Reads;
        public ulong Writes;
        public ulong Others;
        public ulong BytesRead;
        public ulong BytesWritten;
        public ulong BytesOther;
        public nuint ProgramMemory;
        public nuint JobMemory;
        public nuint MostProgramMemory;
        public nuint MostJobMemory;
    }
}
