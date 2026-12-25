using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Files.Domain;

public sealed class UploadSession : Entity
{
    public Guid UserId { get; set; }
    public Guid ModId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long ExpectedSizeBytes { get; set; }
    public int TotalChunks { get; set; } = 1;
    public int ReceivedChunks { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string? ComputedSha256Hex { get; set; }
    public bool IsCompleted { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}

public sealed class DownloadRecord : Entity
{
    public Guid ModId { get; set; }
    public Guid ModFileId { get; set; }
    public Guid? UserId { get; set; }
    public string ClientFingerprintHash { get; set; } = string.Empty;
    public bool IsUnique { get; set; }
    public string Source { get; set; } = "web";
}

public sealed class FileScanLog : Entity
{
    public Guid ModFileId { get; set; }
    public FileScanStatus Status { get; set; }
    public string Engine { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}
