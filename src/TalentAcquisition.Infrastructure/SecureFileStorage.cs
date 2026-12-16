using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;

namespace TalentAcquisition.Infrastructure;

/// <summary>Stores CVs and videos outside wwwroot. Files are only reachable through authorized controller actions.</summary>
public sealed class SecureFileStorage(IWebHostEnvironment environment, IOptions<FileStorageOptions> options) : ISecureFileStorage
{
    private static readonly HashSet<string> ResumeExtensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".docx" };
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".webm", ".mp4" };
    private readonly FileStorageOptions settings = options.Value;

    private string Root => Path.GetFullPath(Path.Combine(environment.ContentRootPath, settings.RootPath));

    public async Task<StoredFile> SaveResumeAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName);
        if (file.Length <= 0 || file.Length > settings.MaxResumeBytes || !ResumeExtensions.Contains(extension))
            throw new InvalidOperationException($"CV must be a non-empty PDF or DOCX file up to {settings.MaxResumeBytes / (1024 * 1024)} MB.");

        var header = await ReadHeaderAsync(file, 4, cancellationToken);
        var isPdf = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        var valid = isPdf
            ? header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46   // %PDF
            : header.Length >= 2 && header[0] == 0x50 && header[1] == 0x4B;                                            // PK (zip/docx)
        if (!valid) throw new InvalidOperationException("The uploaded CV content does not match its file type.");

        var contentType = isPdf ? "application/pdf" : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        return await SaveAsync(file, "resumes", extension, contentType, cancellationToken);
    }

    public async Task<StoredFile> SaveVideoAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName);
        if (file.Length <= 0 || file.Length > settings.MaxVideoBytes || !VideoExtensions.Contains(extension))
            throw new InvalidOperationException($"Video must be a non-empty WEBM or MP4 file up to {settings.MaxVideoBytes / (1024 * 1024)} MB.");

        var header = await ReadHeaderAsync(file, 8, cancellationToken);
        var isWebm = extension.Equals(".webm", StringComparison.OrdinalIgnoreCase);
        var valid = isWebm
            ? header.Length >= 4 && header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3   // EBML
            : header.Length >= 8 && header[4] == 0x66 && header[5] == 0x74 && header[6] == 0x79 && header[7] == 0x70;   // "ftyp"
        if (!valid) throw new InvalidOperationException("The uploaded video content does not match its file type.");

        return await SaveAsync(file, "videos", extension, isWebm ? "video/webm" : "video/mp4", cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var full = Resolve(storagePath);
        return Task.FromResult<Stream?>(full is not null && File.Exists(full) ? File.OpenRead(full) : null);
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var full = Resolve(storagePath);
        if (full is not null && File.Exists(full)) File.Delete(full);
        return Task.CompletedTask;
    }

    private async Task<StoredFile> SaveAsync(IFormFile file, string folder, string extension, string contentType, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Root, folder);
        Directory.CreateDirectory(directory);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        await using (var target = File.Create(Path.Combine(directory, storedName)))
            await file.CopyToAsync(target, cancellationToken);
        return new StoredFile(Path.GetFileName(file.FileName), $"{folder}/{storedName}", contentType, file.Length);
    }

    private static async Task<byte[]> ReadHeaderAsync(IFormFile file, int count, CancellationToken cancellationToken)
    {
        await using var probe = file.OpenReadStream();
        var buffer = new byte[count];
        var read = await probe.ReadAsync(buffer.AsMemory(0, count), cancellationToken);
        return buffer.AsSpan(0, read).ToArray();
    }

    /// <summary>Maps a stored relative path to a full path, refusing anything that escapes the storage root.</summary>
    private string? Resolve(string storagePath)
    {
        var root = Root;
        var full = Path.GetFullPath(Path.Combine(root, storagePath));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
