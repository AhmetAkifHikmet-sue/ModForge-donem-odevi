using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModForge.Platform.Options;

namespace ModForge.Platform.Storage;

public sealed record StoredObjectMetadata(string StorageKey, long SizeBytes, string Sha256Hex, string ContentType);

public interface IObjectStorageService
{
    Task<StoredObjectMetadata> SaveAsync(
        string storageKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);

    Task<string?> TryCreatePresignedDownloadUrlAsync(
        string storageKey,
        string downloadFileName,
        TimeSpan expiry,
        CancellationToken cancellationToken = default);

    Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default);
}

public sealed class LocalDiskStorageService(
    IOptions<StorageOptions> options,
    IHostEnvironment environment) : IObjectStorageService
{
    private readonly string _basePath = Path.GetFullPath(
        Path.IsPathRooted(options.Value.LocalBasePath)
            ? options.Value.LocalBasePath
            : Path.Combine(environment.ContentRootPath, options.Value.LocalBasePath));

    public async Task<StoredObjectMetadata> SaveAsync(
        string storageKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var fullPath = ResolveSafePath(storageKey);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var sha256 = System.Security.Cryptography.SHA256.Create();
        await using var fileStream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

        var buffer = new byte[81920];
        long totalBytes = 0;
        int bytesRead;
        while ((bytesRead = await content.ReadAsync(buffer, cancellationToken)) > 0)
        {
            sha256.TransformBlock(buffer, 0, bytesRead, null, 0);
            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            totalBytes += bytesRead;
        }

        sha256.TransformFinalBlock([], 0, 0);
        var hashHex = Convert.ToHexStringLower(sha256.Hash ?? []);

        return new StoredObjectMetadata(storageKey, totalBytes, hashHex, contentType);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        return Task.FromResult(File.Exists(fullPath));
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public Task<string?> TryCreatePresignedDownloadUrlAsync(
        string storageKey,
        string downloadFileName,
        TimeSpan expiry,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(_basePath);
            var probePath = Path.Combine(_basePath, $".health_{Guid.NewGuid():N}.tmp");
            await using (var stream = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16, true))
            {
                await stream.WriteAsync(new byte[] { 0x4F, 0x4B }, cancellationToken);
            }

            if (File.Exists(probePath))
            {
                File.Delete(probePath);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string ResolveSafePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException("Storage key cannot be empty.", nameof(storageKey));
        }

        var normalizedKey = storageKey.Replace('\\', '/').TrimStart('/');
        var combined = Path.GetFullPath(Path.Combine(_basePath, normalizedKey));
        if (!combined.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid storage key path traversal detected.");
        }

        return combined;
    }
}

public sealed class S3ObjectStorageService : IObjectStorageService, IDisposable
{
    private readonly StorageOptions _options;
    private readonly AmazonS3Client _s3Client;

    public S3ObjectStorageService(IOptions<StorageOptions> options)
    {
        _options = options.Value;
        var config = new AmazonS3Config
        {
            ForcePathStyle = _options.ForcePathStyle,
            RegionEndpoint = RegionEndpoint.GetBySystemName(_options.Region)
        };

        if (!string.IsNullOrWhiteSpace(_options.ServiceUrl))
        {
            config.ServiceURL = _options.ServiceUrl;
        }

        var credentials = new BasicAWSCredentials(_options.AccessKey ?? string.Empty, _options.SecretKey ?? string.Empty);
        _s3Client = new AmazonS3Client(credentials, config);
    }

    public async Task<StoredObjectMetadata> SaveAsync(
        string storageKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        await using var temp = new MemoryStream();
        await content.CopyToAsync(temp, cancellationToken);
        temp.Position = 0;

        var hashBytes = await System.Security.Cryptography.SHA256.HashDataAsync(temp, cancellationToken);
        var hashHex = Convert.ToHexStringLower(hashBytes);
        temp.Position = 0;

        var request = new PutObjectRequest
        {
            BucketName = _options.BucketName,
            Key = storageKey,
            InputStream = temp,
            ContentType = contentType
        };

        await _s3Client.PutObjectAsync(request, cancellationToken);
        return new StoredObjectMetadata(storageKey, temp.Length, hashHex, contentType);
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _s3Client.GetObjectAsync(_options.BucketName, storageKey, cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        try
        {
            await _s3Client.GetObjectMetadataAsync(_options.BucketName, storageKey, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        await _s3Client.DeleteObjectAsync(_options.BucketName, storageKey, cancellationToken);
    }

    public Task<string?> TryCreatePresignedDownloadUrlAsync(
        string storageKey,
        string downloadFileName,
        TimeSpan expiry,
        CancellationToken cancellationToken = default)
    {
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _options.BucketName,
            Key = storageKey,
            Expires = DateTime.UtcNow.Add(expiry),
            ResponseHeaderOverrides = new ResponseHeaderOverrides
            {
                ContentDisposition = $"attachment; filename=\"{downloadFileName}\""
            }
        };

        return Task.FromResult<string?>(_s3Client.GetPreSignedURL(request));
    }

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _s3Client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = _options.BucketName,
                MaxKeys = 1
            }, cancellationToken);
            return response.HttpStatusCode == System.Net.HttpStatusCode.OK;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose() => _s3Client.Dispose();
}
