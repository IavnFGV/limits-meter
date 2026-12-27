using System.Runtime.InteropServices;

namespace LimitsMeter.Core;

/// <summary>Whether Windows counts the traffic of the network that is used now.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class Network
{
    private const uint Fixed = 2, Variable = 4, OverLimit = 0x10000, Roaming = 0x40000;

    public static bool Metered()
    {
        try
        {
            // NetworkListManager; the same numbers as NetworkCostType, without a large library.
            var manager = (ICostManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), throwOnError: true)!)!;
            manager.GetCost(out var cost, IntPtr.Zero);
            Marshal.ReleaseComObject(manager);
            return Counted(cost);
        }
        catch (Exception error) when (error is COMException or InvalidCastException or UnauthorizedAccessException or TypeLoadException or NotSupportedException) { return false; } // The service of Windows is off.
    }

    /// <summary>Zero is not known, for example without a network: that is no reason to stop.</summary>
    internal static bool Counted(uint cost) => (cost & (Fixed | Variable | OverLimit | Roaming)) != 0;

    [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICostManager
    {
        void GetCost(out uint cost, IntPtr address);
    }
}
