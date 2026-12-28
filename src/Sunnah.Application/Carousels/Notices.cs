namespace Sunnah.Application.Carousels;

/// <summary>Messages sent to the approver. Kept together so the wording stays consistent.</summary>
internal static class Notices
{
    public const string Approved = "✅ Approved. Sending it to Buffer.";
    public const string Rejected = "❌ Rejected. Nothing will be posted today.";
    public const string Revising = "✏️ Got it, revising. A new preview will follow.";
    public const string NothingPending = "There's no carousel waiting for approval right now.";
    public const string UnknownButton = "That button isn't recognised. Use the buttons on the latest preview.";
    public const string Help = "Tap ✅ Approve or ❌ Reject on the preview, or reply to it with changes you'd like.";

    public static string Published(string citation) => $"📤 {citation} is queued in Buffer.";
    public static string Failed(DateOnly date, string reason) => $"⚠️ The carousel for {date:yyyy-MM-dd} failed: {reason}";
    public static string NoHadith(int attempts) => $"⚠️ No suitable hadith found after {attempts} tries, so there's no carousel today.";
}
