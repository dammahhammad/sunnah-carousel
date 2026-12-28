using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Infrastructure.Persistence;

namespace Sunnah.Infrastructure.Tests;

public class SunnahDbContextTests
{
    [Fact]
    public async Task Saving_a_changed_slide_stamps_its_draft()
    {
        await using var db = new SunnahDbContext(
            new DbContextOptionsBuilder<SunnahDbContext>().UseNpgsql("Host=unused").AddInterceptors(new SkipDatabase()).Options,
            TimeProvider.System);
        var draft = StoryboardedDraft();
        db.Drafts.Add(draft);
        db.ChangeTracker.AcceptAllChanges(); // as if loaded from the database
        draft.SetBackground(0, "bg-0.png");

        var saved = await db.CommitAsync(CancellationToken.None);

        saved.IsSuccess.Should().BeTrue();
        draft.UpdatedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    private static CarouselDraft StoryboardedDraft()
    {
        var citation = HadithCitation.Create("nawawi40", "40 Hadith an-Nawawi", "1", null, null, "https://sunnah.com/nawawi40:1").Value;
        var draft = CarouselDraft.Create(
            new DateOnly(2026, 1, 1),
            Hadith.Create(citation, null, "Sample text.").Value,
            StyleProfile.Create("style", 1, "{scene}", null).Value);
        var scenes = Enumerable.Range(0, 4).Select(_ => SlideScene.Create("A lamp", "A lamp").Value).ToList();
        draft.ApplyStoryboard(Storyboard.Create("Hook", "Reflection", "Save this", Caption.Create("Caption").Value, scenes).Value, [])
            .IsSuccess.Should().BeTrue();
        return draft;
    }

    private sealed class SkipDatabase : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
