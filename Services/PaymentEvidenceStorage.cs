using System.Text.RegularExpressions;

namespace ClinicAppointmentSystem.Services;

public enum EvidenceKind { Unknown, Jpeg, Png, Pdf }

/// <summary>Validates uploads by real file signature (magic bytes), never by client-supplied type/extension.</summary>
public static class FileSignature
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static EvidenceKind Detect(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return EvidenceKind.Jpeg;
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 &&
            h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) return EvidenceKind.Png;
        if (h.Length >= 5 && h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46 && h[4] == 0x2D) return EvidenceKind.Pdf;
        return EvidenceKind.Unknown;
    }

    public static string Extension(EvidenceKind k) => k switch { EvidenceKind.Jpeg => ".jpg", EvidenceKind.Png => ".png", EvidenceKind.Pdf => ".pdf", _ => "" };
    public static string ContentType(EvidenceKind k) => k switch { EvidenceKind.Jpeg => "image/jpeg", EvidenceKind.Png => "image/png", EvidenceKind.Pdf => "application/pdf", _ => "application/octet-stream" };
}

public interface IPaymentEvidenceStorage
{
    /// <returns>stored file name (opaque GUID + safe extension) or an error message.</returns>
    Task<(string? StoredName, string? Error)> SaveAsync(IFormFile file, CancellationToken ct = default);
    /// <summary>Opens a stored file; null if the name is invalid or the file is missing.</summary>
    (Stream Stream, string ContentType)? Open(string? storedName);
    void Delete(string? storedName);
}

/// <summary>Stores evidence OUTSIDE wwwroot; files are served only through an authorised controller action.</summary>
public class PaymentEvidenceStorage : IPaymentEvidenceStorage
{
    private static readonly Regex NamePattern = new(@"^[0-9a-f]{32}\.(jpg|png|pdf)$", RegexOptions.Compiled);
    private readonly string _root;

    public PaymentEvidenceStorage(IConfiguration config, IWebHostEnvironment env)
    {
        _root = config["Storage:PaymentEvidencePath"] is { Length: > 0 } p ? p : Path.Combine(env.ContentRootPath, "App_Data", "payment-evidence");
        Directory.CreateDirectory(_root);
    }

    public async Task<(string?, string?)> SaveAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file == null || file.Length == 0) return (null, "The evidence file is empty.");
        if (file.Length > FileSignature.MaxBytes) return (null, "The evidence file must be 5 MB or smaller.");
        var header = new byte[8];
        int read;
        await using (var s = file.OpenReadStream()) read = await s.ReadAsync(header.AsMemory(0, 8), ct);
        var kind = FileSignature.Detect(header.AsSpan(0, read));
        if (kind == EvidenceKind.Unknown) return (null, "Only JPG, PNG or PDF files are accepted.");
        var name = Guid.NewGuid().ToString("N") + FileSignature.Extension(kind);
        await using (var src = file.OpenReadStream())
        await using (var dst = new FileStream(Path.Combine(_root, name), FileMode.CreateNew, FileAccess.Write))
            await src.CopyToAsync(dst, ct);
        return (name, null);
    }

    public (Stream, string)? Open(string? storedName)
    {
        if (string.IsNullOrEmpty(storedName)) return null;
        var name = Path.GetFileName(storedName);            // legacy "/uploads/payments/x.png" values reduce to the file name
        if (!NamePattern.IsMatch(name)) return null;
        var full = Path.Combine(_root, name);
        if (!File.Exists(full)) return null;
        var kind = name.EndsWith(".pdf") ? EvidenceKind.Pdf : name.EndsWith(".png") ? EvidenceKind.Png : EvidenceKind.Jpeg;
        return (new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read), FileSignature.ContentType(kind));
    }

    public void Delete(string? storedName)
    {
        if (string.IsNullOrEmpty(storedName)) return;
        var name = Path.GetFileName(storedName);
        if (!NamePattern.IsMatch(name)) return;
        try { File.Delete(Path.Combine(_root, name)); } catch (IOException) { }
    }
}
