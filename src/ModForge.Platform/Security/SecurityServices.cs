using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Platform.Options;
using ModForge.SharedKernel.Constants;

namespace ModForge.Platform.Security;

public sealed record VirusScanResult(FileScanStatus Status, string Engine, string Detail);

public interface IVirusScanner
{
    Task<VirusScanResult> ScanAsync(Stream content, string fileName, string sha256Hex, CancellationToken cancellationToken = default);
}

public sealed class StubDevVirusScanner(ILogger<StubDevVirusScanner> logger) : IVirusScanner
{
    // Standard harmless EICAR test signature used to validate quarantine workflows in development.
    private const string EicarSignature = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

    private static readonly HashSet<string> BlockedExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".bat", ".cmd", ".scr"
    };

    private static readonly HashSet<string> PeHeaderAllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".jar", ".dll"
    };

    public async Task<VirusScanResult> ScanAsync(Stream content, string fileName, string sha256Hex, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var extension = Path.GetExtension(fileName ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(extension) && BlockedExecutableExtensions.Contains(extension))
        {
            logger.LogWarning("StubDevVirusScanner quarantined blocked executable extension in {FileName}.", fileName);
            return new VirusScanResult(FileScanStatus.Infected, "StubDevScanner", $"Blocked executable extension: {extension}");
        }

        var maxRead = (int)Math.Min(content.CanSeek && content.Length > 0 ? content.Length : 4096, 65536);
        var buffer = new byte[maxRead];
        var bytesRead = await content.ReadAsync(buffer.AsMemory(0, maxRead), cancellationToken);

        if (bytesRead >= 2
            && buffer[0] == 0x4D
            && buffer[1] == 0x5A
            && !PeHeaderAllowedExtensions.Contains(extension))
        {
            logger.LogWarning("StubDevVirusScanner detected raw PE MZ header in {FileName}.", fileName);
            return new VirusScanResult(FileScanStatus.Infected, "StubDevScanner", "Suspicious PE executable header (MZ) detected");
        }

        var preview = Encoding.ASCII.GetString(buffer, 0, bytesRead);

        if (preview.Contains(EicarSignature, StringComparison.Ordinal))
        {
            logger.LogWarning("StubDevVirusScanner detected EICAR test signature in {FileName}.", fileName);
            return new VirusScanResult(FileScanStatus.Infected, "StubDevScanner", "EICAR-Test-Signature detected");
        }

        return new VirusScanResult(FileScanStatus.Clean, "StubDevScanner", $"No threats found (SHA-256: {sha256Hex})");
    }
}

public sealed class ClamAvVirusScanner(
    IOptions<VirusScanOptions> options,
    ILogger<ClamAvVirusScanner> logger) : IVirusScanner
{
    public async Task<VirusScanResult> ScanAsync(Stream content, string fileName, string sha256Hex, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(options.Value.ClamAvHost, options.Value.ClamAvPort, cancellationToken);
            await using var network = client.GetStream();

            var command = Encoding.ASCII.GetBytes("zINSTREAM\0");
            await network.WriteAsync(command, cancellationToken);

            var buffer = new byte[8192];
            var sizePrefix = new byte[4];
            int bytesRead;
            while ((bytesRead = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(sizePrefix, bytesRead);
                await network.WriteAsync(sizePrefix, cancellationToken);
                await network.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            }

            await network.WriteAsync(new byte[4], cancellationToken);
            await network.FlushAsync(cancellationToken);

            var responseBuffer = new byte[1024];
            var responseLength = await network.ReadAsync(responseBuffer, cancellationToken);
            var response = Encoding.ASCII.GetString(responseBuffer, 0, responseLength).Trim('\0', '\r', '\n', ' ');

            if (response.EndsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                return new VirusScanResult(FileScanStatus.Clean, "ClamAV", response);
            }

            if (response.Contains("FOUND", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("ClamAV detected malware in {FileName}: {Response}", fileName, response);
                return new VirusScanResult(FileScanStatus.Infected, "ClamAV", response);
            }

            return new VirusScanResult(FileScanStatus.Failed, "ClamAV", response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "ClamAV scan failed for {FileName}.", fileName);
            return new VirusScanResult(FileScanStatus.Failed, "ClamAV", ex.Message);
        }
    }
}

public interface IHmacSigner
{
    string Sign(string payload);
    bool Verify(string payload, string signature);
}

public sealed class HmacSigner(IOptions<SecurityOptions> options) : IHmacSigner
{
    private readonly byte[] _keyBytes = ResolveKey(options.Value.HmacSigningKey);

    public string Sign(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var mac = HMACSHA256.HashData(_keyBytes, Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexStringLower(mac);
    }

    public bool Verify(string payload, string signature)
    {
        if (string.IsNullOrWhiteSpace(payload) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(Sign(payload));
        var actual = Encoding.UTF8.GetBytes(signature);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static byte[] ResolveKey(string configuredKey)
    {
        if (!string.IsNullOrWhiteSpace(configuredKey) && configuredKey.Length >= 32)
        {
            return Encoding.UTF8.GetBytes(configuredKey);
        }

        // Ephemeral random key if unset so secret is never hardcoded in source control.
        return RandomNumberGenerator.GetBytes(32);
    }
}
