namespace PromptToPixels.Integrations.SystemMemory;

/// <summary>
/// Reads the machine's total and available physical memory.
/// </summary>
/// <remarks>
/// This is the seam between code that records system RAM and the operating system. <see cref="WindowsSystemMemoryReader"/>
/// is the real implementation, and <see cref="SystemMemoryReaders.CreateForCurrentPlatform"/> picks it at run time.
/// </remarks>
public interface ISystemMemoryReader
{
    /// <summary>Reads total and available physical memory once.</summary>
    /// <returns>The reading, already checked by <see cref="SystemMemoryReading"/>'s constructor.</returns>
    SystemMemoryReading Read();
}
