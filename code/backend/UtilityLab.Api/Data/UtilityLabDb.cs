using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using UtilityLab.Api.Modules.Lineups;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Api.Modules.Practice;
using UtilityLab.Contracts;

namespace UtilityLab.Api.Data;

public sealed class UtilityLabDb(DbContextOptions<UtilityLabDb> options) : DbContext(options)
{
    public DbSet<Map> Maps => Set<Map>();
    public DbSet<MapVersion> MapVersions => Set<MapVersion>();
    public DbSet<Target> Targets => Set<Target>();
    public DbSet<Lineup> Lineups => Set<Lineup>();
    public DbSet<PracticeSession> Sessions => Set<PracticeSession>();
    public DbSet<Attempt> Attempts => Set<Attempt>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        // Names instead of numbers, so the tables stay readable and reordering an enum is harmless.
        configuration.Properties<GrenadeType>().HaveConversion<string>();
        configuration.Properties<ThrowTechnique>().HaveConversion<string>();
        configuration.Properties<Side>().HaveConversion<string>();
        configuration.Properties<LineupStatus>().HaveConversion<string>();
        configuration.Properties<LineupStepKind>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Map>().HasMany(m => m.Versions).WithOne().HasForeignKey(v => v.MapId);

        model.Entity<Target>(target =>
        {
            target.ComplexProperty(t => t.Position);
            target.HasOne<MapVersion>().WithMany().HasForeignKey(t => t.MapVersionId);
            target.HasMany(t => t.Lineups).WithOne(l => l.Target).HasForeignKey(l => l.TargetId);
        });

        model.Entity<Lineup>(lineup =>
        {
            lineup.ComplexProperty(l => l.Position);
            lineup.ComplexProperty(l => l.Angles);
            lineup.HasMany(l => l.Steps).WithOne().HasForeignKey(s => s.LineupId);
        });

        model.Entity<LineupStep>().HasIndex(s => new { s.LineupId, s.Order }).IsUnique();

        model.Entity<PracticeSession>().HasOne<MapVersion>().WithMany().HasForeignKey(s => s.MapVersionId);

        model.Entity<Attempt>(attempt =>
        {
            attempt.ComplexProperty(a => a.Position);
            attempt.ComplexProperty(a => a.Angles);
            attempt.ComplexProperty(a => a.Landing);
            attempt.HasOne<PracticeSession>().WithMany().HasForeignKey(a => a.SessionId);
            attempt.HasOne<Lineup>().WithMany().HasForeignKey(a => a.LineupId);
            attempt.HasIndex(a => new { a.LineupId, a.ThrownAt });
            attempt.Property(a => a.Path)
                .HasColumnType("jsonb")
                .HasConversion(
                    path => JsonSerializer.Serialize(path, JsonSerializerOptions.Web),
                    json => JsonSerializer.Deserialize<List<WorldPoint>>(json, JsonSerializerOptions.Web) ?? new List<WorldPoint>(),
                    new ValueComparer<IReadOnlyList<WorldPoint>>(
                        (a, b) => a!.SequenceEqual(b!), path => path.Count, path => path.ToList()));
        });
    }
}

/// <summary>Lets the migration tool build the model without a configured database.</summary>
public sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<UtilityLabDb>
{
    public UtilityLabDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<UtilityLabDb>().UseNpgsql("Host=localhost;Database=utilitylab").Options);
}
