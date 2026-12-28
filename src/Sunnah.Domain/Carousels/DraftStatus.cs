namespace Sunnah.Domain.Carousels;

public enum DraftStatus
{
    Drafting,
    GeneratingAssets,
    PendingApproval,
    RevisionRequested,
    Approved,
    Publishing,
    Published,
    Rejected,
    Failed,
}

public enum SlideRole { Hook, Hadith, Reflection, Source }
