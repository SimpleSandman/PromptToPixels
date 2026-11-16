namespace PromptToPixels.Integrations.Gpu;

/// <summary>
/// Creates the <see cref="IGpuCounterSource"/> for the operating system the code is running on.
/// </summary>
/// <remarks>
/// The project targets plain <c>net10.0</c>, so the choice is made at run time. The <see cref="OperatingSystem.IsWindows"/>
/// check is also what lets the platform compatibility analyzer (CA1416, an error in this repository) accept the call to
/// the Windows-only <see cref="WindowsGpuCounterSource"/>.
/// </remarks>
public static class GpuCounterSources
{
    /// <summary>Returns the counter source for the current operating system.</summary>
    /// <returns>A new <see cref="WindowsGpuCounterSource"/> on Windows.</returns>
    /// <exception cref="PlatformNotSupportedException">The operating system is not Windows. No other reader is built.</exception>
    public static IGpuCounterSource CreateForCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsGpuCounterSource();
        }

        throw new PlatformNotSupportedException("Reading GPU adapter memory is only implemented for Windows.");
    }
}
