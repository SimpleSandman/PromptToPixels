namespace PromptToPixels.Integrations.LmStudio;

/// <summary>
/// The parts of one <c>lms ps --json</c> entry the controller uses.
/// </summary>
/// <param name="Identifier">The <c>identifier</c> value. <see cref="LmStudioController.LoadModelAsync"/> compares it with the configured model key.</param>
/// <param name="ModelKey">The <c>modelKey</c> value.</param>
/// <param name="Status">
/// The <c>status</c> value, such as "idle". Kept for logging only. Readiness is never decided from it: in the capture,
/// the model was listed as "idle" while its load was still running.
/// </param>
/// <param name="ContextLength">The <c>contextLength</c> value, a non-negative whole number.</param>
/// <param name="SizeBytes">The <c>sizeBytes</c> value, a non-negative whole number of bytes.</param>
public sealed record LoadedModel(string Identifier, string ModelKey, string Status, long ContextLength, long SizeBytes);
