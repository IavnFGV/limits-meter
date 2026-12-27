using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LimitsMeter.Core;

/// <summary>
/// Everything the widget asks is in one job. Windows ends it together with the widget, even when the widget was killed,
/// and counts what all these programs have used, also those that have ended.
/// </summary>
internal static class Job
{
    // Never closed on purpose: the last handle goes with this process.
    private static readonly IntPtr Handle = Create();

    public static void Take(Process process)
    {
        try { if (Handle != IntPtr.Zero) AssignProcessToJobObject(Handle, process.Handle); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { } // It has already gone.
    }

    /// <summary>Since the start of the widget; memory in bytes.</summary>
    public static (double Processor, long Read, long Memory, long MostMemory) Used()
    {
        if (Handle == IntPtr.Zero || !QueryInformationJobObject(Handle, 8, out Accounting used, Marshal.SizeOf<Accounting>(), IntPtr.Zero)
            || !QueryInformationJobObject(Handle, 9, out Limits limits, Marshal.SizeOf<Limits>(), IntPtr.Zero)) return default;
        return (TimeSpan.FromTicks(used.User + used.Kernel).TotalSeconds, (long)used.ReadBytes, used.Active == 0 ? 0 : Memory(), (long)limits.PeakJob);
    }

    private static long Memory()
    {
        const int most = 64;
        var list = Marshal.AllocHGlobal(8 + most * IntPtr.Size); // JOBOBJECT_BASIC_PROCESS_ID_LIST
        try
        {
            if (!QueryInformationJobObject(Handle, 3, list, 8 + most * IntPtr.Size, IntPtr.Zero)) return 0;
            long sum = 0;
            for (var i = 0; i < Marshal.ReadInt32(list, 4); i++)
                try
                {
                    using var process = Process.GetProcessById((int)Marshal.ReadIntPtr(list, 8 + i * IntPtr.Size));
                    sum += process.PrivateMemorySize64;
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // It has just ended.
            return sum;
        }
        finally { Marshal.FreeHGlobal(list); }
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

    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting // JOBOBJECT_BASIC_AND_IO_ACCOUNTING_INFORMATION
    {
        public long User, Kernel, PeriodUser, PeriodKernel;
        public uint PageFaults, Processes, Active, Terminated;
        public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObjectW(IntPtr security, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(IntPtr job, int kind, out Accounting used, int size, IntPtr returned);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(IntPtr job, int kind, out Limits limits, int size, IntPtr returned);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(IntPtr job, int kind, IntPtr list, int size, IntPtr returned);
}
