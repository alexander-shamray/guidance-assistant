using Microsoft.EntityFrameworkCore;

namespace GuidanceAssistant.Infrastructure.Persistence;

/// <summary>The relational tables. The vector store makes its own, beside them in the same database.</summary>
public sealed class GuidanceDbContext(DbContextOptions<GuidanceDbContext> options) : DbContext(options)
{
    public const string ConnectionName = "Guidance";

    public DbSet<IngestRun> IngestRuns => Set<IngestRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<IngestRun>(run =>
        {
            run.Property(r => r.Id).ValueGeneratedNever();
            run.Property(r => r.Collection).HasMaxLength(128);
            run.Property(r => r.CorpusVersion).HasMaxLength(12);
            run.HasIndex(r => new { r.Collection, r.StartedAt });
        });
}
