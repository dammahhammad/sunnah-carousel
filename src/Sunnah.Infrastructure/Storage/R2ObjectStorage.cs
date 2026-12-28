using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Storage;

/// <summary>Cloudflare R2 through its S3-compatible API. Objects stay private; readers get presigned URLs.</summary>
public sealed class R2ObjectStorage(IAmazonS3 s3, IOptions<AppSettings> options, TimeProvider time) : IObjectStorage
{
    public static AmazonS3Client CreateClient(R2Settings r2) => new(
        new BasicAWSCredentials(r2.AccessKeyId, r2.SecretAccessKey),
        new AmazonS3Config
        {
            ServiceURL = $"https://{r2.AccountId}.r2.cloudflarestorage.com",
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            // R2 rejects the SDK's newer default integrity checksums; only send them when an API requires it.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });

    public async Task<Result> PutAsync(string key, byte[] data, string contentType, CancellationToken ct)
    {
        try
        {
            using var stream = new MemoryStream(data);
            await s3.PutObjectAsync(new PutObjectRequest
            {
                BucketName = options.Value.R2.Bucket,
                Key = key,
                InputStream = stream,
                ContentType = contentType,
                DisablePayloadSigning = true,
            }, ct);
            return Result.Success();
        }
        catch (Exception e) when (e is AmazonServiceException || Transient.Is(e, ct))
        {
            return Error.Failure("Storage.Put", $"Uploading {key} to R2 failed: {e.Message}");
        }
    }

    public Uri GetReadUrl(string key, TimeSpan ttl) => new(s3.GetPreSignedURL(new GetPreSignedUrlRequest
    {
        BucketName = options.Value.R2.Bucket,
        Key = key,
        Verb = HttpVerb.GET,
        Protocol = Protocol.HTTPS,
        Expires = time.GetUtcNow().Add(ttl).UtcDateTime,
    }));
}
