using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace PromptToPixels.Data.Persistence;

public partial class PromptToPixelsDbContext : DbContext
{
    public PromptToPixelsDbContext(DbContextOptions<PromptToPixelsDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Job> Jobs { get; set; }

    public virtual DbSet<JobEvent> JobEvents { get; set; }

    public virtual DbSet<JobStage> JobStages { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Job>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_jobs");

            entity.ToTable("jobs");

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.OriginalPrompt).HasColumnName("original_prompt");
            entity.Property(e => e.RequestedBy).HasColumnName("requested_by");
            entity.Property(e => e.Seed).HasColumnName("seed");
            entity.Property(e => e.Status).HasColumnName("status");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.WorkflowName).HasColumnName("workflow_name");
        });

        modelBuilder.Entity<JobEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("pk_job_events");

            entity.ToTable("job_events");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.FromStatus).HasColumnName("from_status");
            entity.Property(e => e.JobId).HasColumnName("job_id");
            entity.Property(e => e.Message).HasColumnName("message");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            entity.Property(e => e.StageType).HasColumnName("stage_type");
            entity.Property(e => e.ToStatus).HasColumnName("to_status");

            entity.HasOne(d => d.Job).WithMany(p => p.JobEvents)
                .HasForeignKey(d => d.JobId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_job_events_jobs");

            entity.HasOne(d => d.JobStage).WithMany(p => p.JobEvents)
                .HasForeignKey(d => new { d.JobId, d.StageType })
                .HasConstraintName("fk_job_events_job_stages");
        });

        modelBuilder.Entity<JobStage>(entity =>
        {
            entity.HasKey(e => new { e.JobId, e.StageType }).HasName("pk_job_stages");

            entity.ToTable("job_stages");

            entity.HasIndex(e => new { e.JobId, e.Sequence }, "uq_job_stages_job_id_sequence").IsUnique();

            entity.Property(e => e.JobId).HasColumnName("job_id");
            entity.Property(e => e.StageType).HasColumnName("stage_type");
            entity.Property(e => e.AttemptCount).HasColumnName("attempt_count");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.Engine).HasColumnName("engine");
            entity.Property(e => e.EngineVersion).HasColumnName("engine_version");
            entity.Property(e => e.Input)
                .HasColumnType("jsonb")
                .HasColumnName("input");
            entity.Property(e => e.LastError).HasColumnName("last_error");
            entity.Property(e => e.Metrics)
                .HasColumnType("jsonb")
                .HasColumnName("metrics");
            entity.Property(e => e.ModelName).HasColumnName("model_name");
            entity.Property(e => e.OutOfScopeReason).HasColumnName("out_of_scope_reason");
            entity.Property(e => e.Output)
                .HasColumnType("jsonb")
                .HasColumnName("output");
            entity.Property(e => e.Sequence).HasColumnName("sequence");
            entity.Property(e => e.StartedAt).HasColumnName("started_at");
            entity.Property(e => e.Status).HasColumnName("status");

            entity.HasOne(d => d.Job).WithMany(p => p.JobStages)
                .HasForeignKey(d => d.JobId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_job_stages_jobs");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
