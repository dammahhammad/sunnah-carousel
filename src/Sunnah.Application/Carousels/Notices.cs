namespace Sunnah.Application.Carousels;

/// <summary>Messages sent to the approver. Kept together so the wording stays consistent.</summary>
internal static class Notices
{
    public const string HadithAccepted = "✅ Accepted. The carousel is being made; the preview will follow.";
    public const string HadithRejected = "❌ Rejected. Another hadith will follow.";
    public const string HadithNeedsAButton = "Use the buttons under the hadith to accept or reject it.";
    public const string Approved = "✅ Approved. Sending it to Buffer.";
    public const string Rejected = "❌ Rejected. Nothing will be posted today.";
    public const string Revising = "✏️ Got it, revising. A new preview will follow.";
    public const string NothingPending = "There's no carousel waiting for approval right now.";
    public const string UnknownButton = "That button isn't recognised. Use the buttons on the latest preview.";
    public const string Help = "Each day you get a hadith to accept or reject. Once you accept one, you get a preview: tap ✅ Approve or ❌ Reject, or reply to it with changes you'd like.";

    public static string Published(string citation) => $"📤 {citation} is queued in Buffer.";
    public static string Failed(DateOnly date, string reason) => $"⚠️ The carousel for {date:yyyy-MM-dd} failed: {reason}";
}
