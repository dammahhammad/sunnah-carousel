using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Infrastructure.Persistence;

internal sealed class CarouselDraftConfiguration : IEntityTypeConfiguration<CarouselDraft>
{
    public const string DraftIdColumn = "DraftId";

    public void Configure(EntityTypeBuilder<CarouselDraft> b)
    {
        b.ToTable("carousel_drafts");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.Property(d => d.Status).HasConversion<string>().HasMaxLength(32);
        b.Property(d => d.HadithKey).HasMaxLength(100);
        b.Property(d => d.ApprovalMessageId).HasMaxLength(100);
        b.Property(d => d.ExternalPostId).HasMaxLength(100);
        b.Property(d => d.FailureReason).HasMaxLength(1000);
        b.Property<uint>("Version").IsRowVersion(); // Postgres xmin

        b.HasIndex(d => d.ScheduledFor).IsUnique();
        b.HasIndex(d => d.HadithKey).IsUnique();
        b.HasIndex(d => d.ApprovalMessageId).IsUnique();
        b.HasIndex(d => d.ExternalPostId).IsUnique();
        b.HasIndex(d => new { d.Status, d.UpdatedAt })
            .HasFilter("status IN ('PendingHadithApproval', 'HadithRejected', 'Drafting', 'GeneratingAssets', 'RevisionRequested', 'Approved', 'Publishing', 'PendingApproval')");

        b.ComplexProperty(d => d.Hadith, h =>
        {
            h.Property(x => x.Narrator).HasColumnName("hadith_narrator");
            h.Property(x => x.Text).HasColumnName("hadith_text");
            h.ComplexProperty(x => x.Citation, c =>
            {
                c.Property(x => x.Collection).HasColumnName("hadith_collection").HasMaxLength(64);
                c.Property(x => x.CollectionName).HasColumnName("hadith_collection_name").HasMaxLength(200);
                c.Property(x => x.HadithNumber).HasColumnName("hadith_number").HasMaxLength(32);
                c.Property(x => x.BookNumber).HasColumnName("hadith_book_number").HasMaxLength(32);
                c.Property(x => x.Grade).HasColumnName("hadith_grade").HasMaxLength(200);
                c.Property(x => x.SourceUrl).HasColumnName("hadith_source_url").HasMaxLength(500);
            });
        });

        b.Property(d => d.Style)
            .HasColumnType("jsonb")
            .HasConversion(v => StyleJson.Write(v), s => StyleJson.Read(s));

        b.Property(d => d.Caption)
            .HasMaxLength(Caption.MaxChars)
            .HasConversion(v => v!.Text, s => Caption.Create(s).Value);

        b.HasMany(d => d.Slides).WithOne().HasForeignKey(DraftIdColumn).IsRequired().OnDelete(DeleteBehavior.Cascade);
        b.Navigation(d => d.Slides).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.OwnsMany(d => d.RevisionRequests, r =>
        {
            r.ToTable("revision_requests");
            r.WithOwner().HasForeignKey(DraftIdColumn);
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).ValueGeneratedNever();
            r.Property(x => x.Feedback).HasMaxLength(CarouselDraft.FeedbackMaxChars);
        });
        b.Navigation(d => d.RevisionRequests).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.Ignore(d => d.CanFail);
        b.Ignore(d => d.LatestFeedback);
        b.Ignore(d => d.HadithAttempt);
        b.Ignore(d => d.SlideCount);
        b.Ignore(d => d.OrderedSlides);
    }
}

internal sealed class SlideConfiguration : IEntityTypeConfiguration<Slide>
{
    public void Configure(EntityTypeBuilder<Slide> b)
    {
        b.ToTable("slides");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.HasIndex(CarouselDraftConfiguration.DraftIdColumn, nameof(Slide.Index)).IsUnique();
        b.Property(s => s.Role).HasConversion<string>().HasMaxLength(16);
        b.Property(s => s.ScenePrompt).HasMaxLength(SlideScene.ScenePromptMaxChars);
        b.Property(s => s.AltText).HasMaxLength(SlideScene.AltTextMaxChars);
        b.Property(s => s.BackgroundKey).HasMaxLength(300);
        b.Property(s => s.RenderedKey).HasMaxLength(300);

        b.ComplexProperty(s => s.Content, c =>
        {
            c.Property(x => x.Headline).HasColumnName("headline").HasMaxLength(200);
            c.Property(x => x.Body).HasColumnName("body").HasMaxLength(1000);
            c.Property(x => x.Footnote).HasColumnName("footnote").HasMaxLength(200);
        });

        b.Property(s => s.UserTags)
            .HasColumnType("jsonb")
            .HasConversion(v => UserTagsJson.Write(v), s => UserTagsJson.Read(s), UserTagsJson.Comparer);

        b.Ignore(s => s.NeedsBackground);
        b.Ignore(s => s.NeedsRender);
    }
}

internal sealed class InboundMessageConfiguration : IEntityTypeConfiguration<InboundMessage>
{
    public void Configure(EntityTypeBuilder<InboundMessage> b)
    {
        b.ToTable("inbound_messages");
        b.HasKey(m => new { m.Provider, m.ProviderMessageId });
        b.Property(m => m.Provider).HasMaxLength(32);
        b.Property(m => m.ProviderMessageId).HasMaxLength(100);
        b.Property(m => m.Kind).HasMaxLength(32);
        b.Property(m => m.Payload).HasColumnType("jsonb");
        b.HasIndex(m => m.DraftId);
    }
}

// Value objects keep private constructors, so JSON goes through small DTOs and back through Create().

internal static class StyleJson
{
    private sealed record Dto(string Name, int Version, string ScenePromptTemplate, string NegativePrompt);

    public static string Write(StyleProfile v) =>
        JsonSerializer.Serialize(new Dto(v.Name, v.Version, v.ScenePromptTemplate, v.NegativePrompt));

    public static StyleProfile Read(string json)
    {
        var dto = JsonSerializer.Deserialize<Dto>(json) ?? throw new InvalidOperationException("Stored style is empty.");
        return StyleProfile.Create(dto.Name, dto.Version, dto.ScenePromptTemplate, dto.NegativePrompt).Value;
    }
}

internal static class UserTagsJson
{
    private sealed record Dto(string Username, double X, double Y);

    public static readonly ValueComparer<IReadOnlyList<InstagramUserTag>> Comparer = new(
        (a, b) => a!.SequenceEqual(b!),
        v => v.Aggregate(0, (hash, tag) => HashCode.Combine(hash, tag.GetHashCode())),
        v => v.ToList());

    public static string Write(IReadOnlyList<InstagramUserTag> v) =>
        JsonSerializer.Serialize(v.Select(t => new Dto(t.Username, t.X, t.Y)));

    public static IReadOnlyList<InstagramUserTag> Read(string json) =>
        (JsonSerializer.Deserialize<List<Dto>>(json) ?? [])
            .Select(d => InstagramUserTag.Create(d.Username, d.X, d.Y).Value)
            .ToList();
}
