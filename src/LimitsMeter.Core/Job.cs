using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LimitsMeter.Core;

/// <summary>Everything the widget asks is in one job, and Windows ends it together with the widget, even when the widget was killed.</summary>
internal static class Job
{
    // Never closed on purpose: the last handle goes with this process.
    private static readonly IntPtr Handle = Create();

    public static void Take(Process process)
    {
        try { if (Handle != IntPtr.Zero) AssignProcessToJobObject(Handle, process.Handle); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { } // It has already gone.
    }

    private static IntPtr Create()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        var limits = new Limits { Flags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        return job != IntPtr.Zero && SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<Limits>()) ? job : IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint LeastMemory, MostMemory;
        public uint Processes;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObjectW(IntPtr security, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
}
