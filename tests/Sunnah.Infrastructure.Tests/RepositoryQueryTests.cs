using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Infrastructure.Persistence;

namespace Sunnah.Infrastructure.Tests;

/// <summary>EF only finds out at run time that a query can't become SQL, so run each one against a stand-in database.</summary>
public class RepositoryQueryTests
{
    [Fact]
    public async Task Every_query_translates_to_sql()
    {
        var database = new EmptyDatabase();
        await using var db = new SunnahDbContext(
            new DbContextOptionsBuilder<SunnahDbContext>()
                .UseNpgsql("Host=unused").UseSnakeCaseNamingConvention()
                .AddInterceptors(database, new NoConnection()).Options,
            TimeProvider.System);
        var drafts = new CarouselDraftRepository(db);
        var citation = HadithCitation.Create("nawawi40", "40 Hadith an-Nawawi", "1", null, null, "https://sunnah.com/nawawi40:1").Value;
        var ct = CancellationToken.None;

        await drafts.GetAsync(Guid.NewGuid(), ct);
        await drafts.GetForDateAsync(new DateOnly(2026, 1, 1), ct);
        await drafts.GetByApprovalMessageIdAsync("1", ct);
        await drafts.GetLatestPendingAsync(ct);
        await drafts.IsHadithUsedAsync(citation, ct);
        await drafts.GetStuckAsync(DateTimeOffset.UtcNow, ct);
        await drafts.ListRecentAsync(30, ct);
        await new InboundMessageStore(db).ExistsAsync("telegram", "1", ct);

        database.Commands.Should().HaveCount(8);
        database.Commands[4].Should().Contain("rejected_hadith_keys", "a rejected hadith must not come back");
        database.Commands[5].Should().Contain("'HadithRejected'").And.Contain("approval_message_id IS NULL");
        database.Commands[6].Should().Contain("ORDER BY").And.Contain("LIMIT").And.NotContain("slides");
    }

    private sealed class EmptyDatabase : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            var table = new DataTable();
            if (command.CommandText.Contains("EXISTS"))
            {
                table.Columns.Add("exists", typeof(bool));
                table.Rows.Add(false);
            }

            return ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }

    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
    }
}
