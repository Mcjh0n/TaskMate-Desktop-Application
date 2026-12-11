using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;
using TaskMate.Infrastructure.Reports;

namespace TaskMate.Api.Services;

public sealed class ReportEvidenceStorage(IWebHostEnvironment environment, IOptions<TaskMateOptions> options)
{
    public async Task<TaskMateReportEvidence> StoreAsync(
        Guid reportId, Guid uploaderId, IFormFile file, CancellationToken cancellationToken)
    {
        var rules = options.Value.Reports;
        if (file.Length <= 0 || file.Length > Math.Clamp(rules.EvidenceMaxBytes, 1, 50_000_000))
            throw new InvalidOperationException("Evidence files must be between 1 byte and the configured size limit.");

        var extension = Path.GetExtension(file.FileName).TrimStart('.').ToLowerInvariant();
        var allowed = rules.EvidenceExtensions.Select(item => item.Trim().TrimStart('.').ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        if (!allowed.Contains(extension) || extension is not ("jpg" or "jpeg" or "png" or "pdf"))
            throw new InvalidOperationException("Evidence files must use an allowed JPG, PNG, or PDF format.");

        var relativePath = Path.Combine("reports", reportId.ToString("N"), $"{Guid.NewGuid():N}.{extension}");
        var root = GetRoot(rules.EvidencePath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The evidence path is invalid.");

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        try
        {
            await using (var target = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            await using (var source = file.OpenReadStream())
            {
                await source.CopyToAsync(target, cancellationToken);
            }
            if (!await HasExpectedSignatureAsync(fullPath, extension, cancellationToken))
                throw new InvalidOperationException("The evidence file content does not match its file type.");

            var originalName = Path.GetFileName(file.FileName);
            originalName = new string(originalName.Where(character => !char.IsControl(character)).ToArray());
            if (string.IsNullOrWhiteSpace(originalName)) originalName = "evidence";
            if (originalName.Length > 255) originalName = originalName[..255];

            return new TaskMateReportEvidence
            {
                Id = Guid.NewGuid(),
                ReportId = reportId,
                UploadedBy = uploaderId,
                OriginalName = originalName,
                StoredPath = relativePath,
                Mime = extension is "jpg" or "jpeg" ? "image/jpeg" : extension == "png" ? "image/png" : "application/pdf",
                SizeBytes = file.Length,
                CreatedAt = DateTimeOffset.UtcNow,
            };
        }
        catch
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
            throw;
        }
    }

    public string ResolvePath(string storedPath, string? configuredRoot)
    {
        var root = GetRoot(configuredRoot);
        var fullPath = Path.GetFullPath(Path.Combine(root, storedPath));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The evidence path is invalid.");
        return fullPath;
    }

    public void DeleteStored(string storedPath, string? configuredRoot)
    {
        var path = ResolvePath(storedPath, configuredRoot);
        if (File.Exists(path)) File.Delete(path);
    }

    private string GetRoot(string? configuredRoot)
    {
        var path = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "evidence")
            : Path.IsPathRooted(configuredRoot)
                ? configuredRoot
                : Path.Combine(environment.ContentRootPath, configuredRoot);
        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static async Task<bool> HasExpectedSignatureAsync(string path, string extension, CancellationToken cancellationToken)
    {
        byte[] expected = extension switch
        {
            "jpg" or "jpeg" => [0xFF, 0xD8, 0xFF],
            "png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            "pdf" => "%PDF-"u8.ToArray(),
            _ => [],
        };
        var actual = new byte[expected.Length];
        await using var stream = File.OpenRead(path);
        await stream.ReadExactlyAsync(actual, cancellationToken);
        return actual.AsSpan().SequenceEqual(expected);
    }
}
