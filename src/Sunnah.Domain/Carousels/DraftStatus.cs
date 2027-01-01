namespace Sunnah.Domain.Carousels;

public enum DraftStatus
{
    PendingHadithApproval,
    HadithRejected,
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
