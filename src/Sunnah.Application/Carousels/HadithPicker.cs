using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Finds a random hadith that fits the slides and was never used or rejected before.</summary>
public sealed class HadithPicker(
    IHadithProvider hadiths, ICarouselDraftRepository drafts, IOptions<CarouselOptions> options, ILogger<HadithPicker> logger)
{
    /// <summary>Fails with <see cref="CarouselErrors.NoSuitableHadithCode"/> if no candidate fits; any other error means the provider isn't working.</summary>
    public async Task<Result<Hadith>> PickAsync(CancellationToken ct)
    {
        var attempts = options.Value.MaxHadithAttempts;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var candidate = await hadiths.GetRandomAsync(ct);
            if (candidate.IsFailure)
            {
                // Only an unsuitable hadith is worth another try; an outage or a refused key would fail every time.
                if (candidate.Error.Type != ErrorType.Validation) return candidate.Error;

                logger.LogInformation("Hadith candidate skipped: {Reason}", candidate.Error.Message);
                continue;
            }

            if (!await drafts.IsHadithUsedAsync(candidate.Value.Citation, ct)) return candidate;
        }

        logger.LogError("No suitable hadith after {Attempts} attempts", attempts);
        return CarouselErrors.NoSuitableHadith(attempts);
    }
}
