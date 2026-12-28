namespace Sunnah.Domain.Carousels;

public sealed class RevisionRequest
{
    private RevisionRequest() { } // EF

    internal RevisionRequest(int revision, string feedback, DateTimeOffset requestedAt)
    {
        Id = Guid.CreateVersion7();
        Revision = revision;
        Feedback = feedback;
        RequestedAt = requestedAt;
    }

    public Guid Id { get; private set; }

    /// <summary>The revision the feedback was given on.</summary>
    public int Revision { get; private set; }

    public string Feedback { get; private set; } = string.Empty;
    public DateTimeOffset RequestedAt { get; private set; }
}
