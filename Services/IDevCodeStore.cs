using System.Collections.Concurrent;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// In-memory store for verification codes that could not be emailed (SMTP
/// not configured or send failed). Used ONLY in the Development environment
/// so the developer can see the code on the verify page without checking email.
///
/// This is a singleton — the code persists across requests until the user
/// verifies or requests a new code. It is NOT persisted to the database (the
/// database stores only the hash). Cleared on successful verification.
/// </summary>
public interface IDevCodeStore
{
    /// <summary>Stores a plain-text code for a user (overwrites any previous).</summary>
    void Store(string userId, string code);

    /// <summary>Retrieves the stored code, or null if none exists.</summary>
    string? Retrieve(string userId);

    /// <summary>Removes the stored code (called after successful verification).</summary>
    void Clear(string userId);
}

/// <summary>
/// Thread-safe singleton implementation using ConcurrentDictionary.
/// </summary>
public class DevCodeStore : IDevCodeStore
{
    private readonly ConcurrentDictionary<string, string> _codes = new();

    public void Store(string userId, string code) => _codes[userId] = code;
    public string? Retrieve(string userId) => _codes.TryGetValue(userId, out var c) ? c : null;
    public void Clear(string userId) => _codes.TryRemove(userId, out _);
}
