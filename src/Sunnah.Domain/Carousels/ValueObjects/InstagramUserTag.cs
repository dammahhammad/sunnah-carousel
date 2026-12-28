using System.Text.RegularExpressions;
using Sunnah.Domain.Common;

namespace Sunnah.Domain.Carousels.ValueObjects;

/// <summary>An Instagram account tagged on a slide at (X, Y), both 0..1 from the top-left.</summary>
public sealed partial record InstagramUserTag
{
    private InstagramUserTag(string username, double x, double y)
    {
        Username = username;
        X = x;
        Y = y;
    }

    public string Username { get; }
    public double X { get; }
    public double Y { get; }

    public static Result<InstagramUserTag> Create(string? username, double x, double y)
    {
        username = username?.Trim().TrimStart('@') ?? string.Empty;
        if (!Handle().IsMatch(username)) return CarouselErrors.InvalidUserTag($"'{username}' is not a valid Instagram handle.");
        if (x is < 0 or > 1 || y is < 0 or > 1) return CarouselErrors.InvalidUserTag("Tag positions must be between 0 and 1.");
        return new InstagramUserTag(username, x, y);
    }

    [GeneratedRegex("^[A-Za-z0-9._]{1,30}$")]
    private static partial Regex Handle();
}
