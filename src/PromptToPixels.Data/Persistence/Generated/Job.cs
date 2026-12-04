using System;
using System.Collections.Generic;

namespace PromptToPixels.Data.Persistence;

public partial class Job
{
    public Guid Id { get; set; }

    public string Status { get; set; } = null!;

    public string OriginalPrompt { get; set; } = null!;

    public long Seed { get; set; }

    public string WorkflowName { get; set; } = null!;

    public string? RequestedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual ICollection<JobEvent> JobEvents { get; set; } = new List<JobEvent>();

    public virtual ICollection<JobStage> JobStages { get; set; } = new List<JobStage>();
}
