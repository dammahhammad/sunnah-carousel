using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels;

public sealed class InvalidDraftTransitionException(Guid draftId, DraftStatus from, DraftStatus to)
    : DomainException($"Carousel draft {draftId} cannot move from {from} to {to}.")
{
    public DraftStatus From { get; } = from;
    public DraftStatus To { get; } = to;
}
