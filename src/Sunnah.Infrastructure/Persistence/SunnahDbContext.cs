using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Persistence;

public sealed class SunnahDbContext(DbContextOptions<SunnahDbContext> options, TimeProvider time) : DbContext(options), IUnitOfWork
{
    public DbSet<CarouselDraft> Drafts => Set<CarouselDraft>();
    public DbSet<InboundMessage> InboundMessages => Set<InboundMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SunnahDbContext).Assembly);

    public async Task<Result> CommitAsync(CancellationToken ct)
    {
        try
        {
            await SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return PersistenceErrors.Concurrency;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            return PersistenceErrors.UniqueViolation(pg.ConstraintName);
        }
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTimes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // A slide change also bumps its draft's UpdatedAt, which the stuck-draft sweeper relies on.
    private void StampTimes()
    {
        var now = time.GetUtcNow();
        var draftsWithChangedSlides = ChangeTracker.Entries<Slide>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => e.Property<Guid>(CarouselDraftConfiguration.DraftIdColumn).CurrentValue)
            .ToHashSet();

        foreach (var entry in ChangeTracker.Entries<CarouselDraft>())
        {
            if (entry.State == EntityState.Added) entry.Property(d => d.CreatedAt).CurrentValue = now;
            if (entry.State is EntityState.Added or EntityState.Modified || draftsWithChangedSlides.Contains(entry.Entity.Id))
                entry.Property(d => d.UpdatedAt).CurrentValue = now;
        }
    }
}
