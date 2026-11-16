namespace PromptToPixels.Integrations.SystemMemory;

/// <summary>
/// Creates the <see cref="ISystemMemoryReader"/> for the operating system the code is running on.
/// </summary>
/// <remarks>
/// The project targets plain <c>net10.0</c>, so the choice is made at run time. The <see cref="OperatingSystem.IsWindows"/>
/// check is also what lets the platform compatibility analyzer (CA1416, an error in this repository) accept the call to
/// the Windows-only <see cref="WindowsSystemMemoryReader"/>.
/// </remarks>
public static class SystemMemoryReaders
{
    /// <summary>Returns the system memory reader for the current operating system.</summary>
    /// <returns>A new <see cref="WindowsSystemMemoryReader"/> on Windows.</returns>
    /// <exception cref="PlatformNotSupportedException">The operating system is not Windows. No other reader is built.</exception>
    public static ISystemMemoryReader CreateForCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsSystemMemoryReader();
        }

        throw new PlatformNotSupportedException("Reading system memory is only implemented for Windows.");
    }
}
