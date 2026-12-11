using Microsoft.EntityFrameworkCore;
using JobHunterApp.Models;

namespace JobHunterApp.Data;

public class JobHunterDbContext : DbContext
{
    public JobHunterDbContext(DbContextOptions<JobHunterDbContext> options) : base(options)
    {
    }

    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<JobDiagnostic> JobDiagnostics => Set<JobDiagnostic>();
    public DbSet<JobSearchQuery> JobSearchQueries => Set<JobSearchQuery>();
    public DbSet<JobAuditLog> JobAuditLogs => Set<JobAuditLog>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<JobApplication>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.Platform, e.ExternalJobId }).IsUnique();
        });

        modelBuilder.Entity<JobDiagnostic>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.JobApplicationId);
        });
    }
}
