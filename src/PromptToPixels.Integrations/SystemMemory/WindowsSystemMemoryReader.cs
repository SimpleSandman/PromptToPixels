using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PromptToPixels.Integrations.SystemMemory;

/// <summary>
/// Reads total and available physical memory on Windows with the Win32 function <c>GlobalMemoryStatusEx</c>.
/// </summary>
/// <remarks>
/// <para>
/// The function is declared with <see cref="LibraryImportAttribute"/>, so its marshalling stub is generated at compile
/// time. That generated code is why the project sets <c>AllowUnsafeBlocks</c>; nothing here is hand-written unsafe code.
/// </para>
/// <para>
/// Only <c>ullTotalPhys</c> and <c>ullAvailPhys</c> are used. <c>dwMemoryLoad</c> is not, because "used" is derived
/// from the two byte counts by <see cref="SystemMemoryReading.UsedBytes"/>.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsSystemMemoryReader : ISystemMemoryReader
{
    /// <inheritdoc/>
    /// <exception cref="Win32Exception"><c>GlobalMemoryStatusEx</c> failed. The exception carries the last Win32 error.</exception>
    /// <exception cref="OverflowException">A byte count does not fit in a <see cref="long"/>.</exception>
    public SystemMemoryReading Read()
    {
        // dwLength must hold the structure size before the call: 2 four-byte fields plus 7 eight-byte fields, 64 bytes.
        MEMORYSTATUSEX status = new() { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };

        if (!GlobalMemoryStatusEx(ref status))
        {
            // SetLastError = true makes the generated stub save the error, which GetLastPInvokeError then returns.
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        // checked: a value above long.MaxValue throws instead of turning negative.
        return new SystemMemoryReading(checked((long)status.ullTotalPhys), checked((long)status.ullAvailPhys));
    }

    // Returns a nonzero BOOL on success and zero on failure (sysinfoapi.h). MarshalAs(UnmanagedType.Bool) maps that
    // four-byte BOOL to a C# bool.
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    // The Win32 MEMORYSTATUSEX structure, field for field in the documented order, with the documented names so it can
    // be checked against sysinfoapi.h. Every field is a plain integer, so the struct is blittable.
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}
