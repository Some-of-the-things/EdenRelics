namespace Eden_Relics_BE.Services;

/// <summary>
/// Limits two-factor guesses per account, whatever address they come from: 5 wrong codes, then
/// nothing is accepted until 15 minutes after the first. Per account rather than per sign-in,
/// because someone who knows the password can start as many sign-ins as they like.
/// Held in memory: the API runs as a single web instance.
/// </summary>
public class MfaAttemptLimiter(TimeProvider? clock = null)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public const string LockedMessage = "Too many wrong codes. Please wait 15 minutes and try again.";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<Guid, (int Attempts, DateTimeOffset Started)> _attempts = [];
    private readonly Lock _lock = new();

    /// <summary>
    /// Call before checking a code. Counts the attempt first, so simultaneous guesses can't slip
    /// past the limit. False means refuse without checking.
    /// </summary>
    public bool TryBegin(Guid userId)
    {
        lock (_lock)
        {
            DateTimeOffset now = _clock.GetUtcNow();
            if (!_attempts.TryGetValue(userId, out (int Attempts, DateTimeOffset Started) entry) || now - entry.Started >= Window)
            {
                entry = (0, now);
            }
            if (entry.Attempts >= MaxFailures)
            {
                return false;
            }
            _attempts[userId] = (entry.Attempts + 1, entry.Started);
            return true;
        }
    }

    /// <summary>Call after a correct code.</summary>
    public void Succeeded(Guid userId)
    {
        lock (_lock)
        {
            _attempts.Remove(userId);
        }
    }
}
