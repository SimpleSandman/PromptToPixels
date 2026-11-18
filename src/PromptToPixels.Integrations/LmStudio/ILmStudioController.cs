namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// The public operations of <see cref="LmStudioController"/>, as a test seam.
/// </summary>
/// <remarks>
/// Code that loads and unloads the LLM depends on this interface so its own tests can use a fake instead of a controller
/// that runs <c>lms</c>. <see cref="LmStudioController"/> is the implementation, and its members carry the detailed docs:
/// what each command runs, what "ready" means, and the exceptions.
/// </remarks>
public interface ILmStudioController
{
    /// <summary>Lists the models LM Studio has loaded.</summary>
    Task<IReadOnlyList<LoadedModel>> GetLoadedModelsAsync(CancellationToken ct);

    /// <summary>Loads the configured model, checks that it is then listed, and returns how long the load command ran.</summary>
    Task<TimeSpan> LoadModelAsync(CancellationToken ct);

    /// <summary>Unloads every loaded model and returns how many were listed before the unload.</summary>
    Task<int> UnloadAllAsync(CancellationToken ct);
}
