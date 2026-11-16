namespace PromptToPixels.Integrations.ComfyUi;

/// <summary>
/// One image a finished ComfyUI job saved, as its GET /history/{prompt_id} entry lists it under <c>outputs</c>.
/// </summary>
/// <remarks>
/// The three file fields are kept exactly as ComfyUI sent them. The image itself stays in ComfyUI's output folder;
/// this record only points at it. Fetching the image over HTTP is not built or verified yet.
/// </remarks>
/// <param name="NodeId">The id of the output node that saved the image, such as "46" for the SaveImage node.</param>
/// <param name="FileName">The <c>filename</c> value, such as "prompt-to-pixels_00002_.png".</param>
/// <param name="Subfolder">The <c>subfolder</c> value under ComfyUI's output folder. It can be empty.</param>
/// <param name="Type">The <c>type</c> value. The one captured response has "output" for a saved image.</param>
public sealed record OutputImage(string NodeId, string FileName, string Subfolder, string Type);
