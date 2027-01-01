using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels;

public static class CarouselErrors
{
    public static readonly Error HadithEmpty = Error.Validation("Hadith.Empty", "The hadith text is empty.");

    public static Error NarratorTooLong(int length) =>
        Error.Validation("Hadith.NarratorTooLong", $"The narrator line is {length} characters, too long for a slide.");

    public static Error HadithTooLong(int length) => Error.Validation(
        "Hadith.TooLong",
        $"The hadith is {length} characters and can't be split into two legible slides at a sentence boundary.");

    public static Error InvalidCitation(string reason) => Error.Validation("Hadith.InvalidCitation", reason);

    public static Error SlideTextMissing(SlideRole role, string field) =>
        Error.Validation("Slide.TextMissing", $"The {role} slide has no {field}.");

    public static Error SlideTextTooLong(SlideRole role, string field, int max) =>
        Error.Validation("Slide.TextTooLong", $"The {role} slide's {field} is longer than {max} characters.");

    public static Error InvalidScene(string reason) => Error.Validation("Slide.InvalidScene", reason);

    public static Error SceneCountMismatch(int expected, int actual) => Error.Validation(
        "Storyboard.SceneCountMismatch", $"The storyboard has {actual} slide scenes but the carousel needs {expected}.");

    public static Error InvalidStoryboard(string reason) => Error.Validation("Storyboard.Invalid", reason);
    public static Error InvalidCaption(string reason) => Error.Validation("Caption.Invalid", reason);
    public static Error InvalidUserTag(string reason) => Error.Validation("UserTag.Invalid", reason);
    public static Error InvalidStyle(string reason) => Error.Validation("Style.Invalid", reason);
    public static Error InvalidFeedback(string reason) => Error.Validation("Revision.InvalidFeedback", reason);

    public static readonly Error HadithAlreadyDecided = Error.Conflict(
        "Carousel.HadithAlreadyDecided", "That hadith has already been decided on. Use the buttons on the latest message.");

    public const string NoSuitableHadithCode = "Hadith.NoneSuitable";

    public static Error NoSuitableHadith(int attempts) =>
        Error.Failure(NoSuitableHadithCode, $"No suitable hadith found after {attempts} tries.");

    public static Error StaleRevision(int requested, int current) => Error.Conflict(
        "Carousel.StaleRevision",
        $"That preview is revision {requested}, but the latest is revision {current}. Use the buttons on the latest preview.");

    public static Error NotPendingApproval(DraftStatus status) => Error.Conflict(
        "Carousel.NotPendingApproval", $"This carousel isn't waiting for approval any more (it's {status}).");
}
