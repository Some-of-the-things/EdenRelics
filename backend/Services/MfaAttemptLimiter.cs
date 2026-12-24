namespace Eden_Relics_BE.Services;

/// <summary>
/// Limits two-factor guesses per account, whatever address they come from: 5 wrong codes, then
/// nothing is accepted until 15 minutes after the first. Per account rather than per sign-in,
/// because someone who knows the password can start as many sign-ins as they like.
/// </summary>
public class MfaAttemptLimiter(ISharedStateStore state)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public const string LockedMessage = "Too many wrong codes. Please wait 15 minutes and try again.";

    /// <summary>
    /// Call before checking a code. Counts the attempt first, so simultaneous guesses can't slip
    /// past the limit. False means refuse without checking.
    /// </summary>
    public async Task<bool> TryBeginAsync(Guid userId) => await state.IncrementAsync(Key(userId), Window) <= MaxFailures;

    /// <summary>Call after a correct code.</summary>
    public Task SucceededAsync(Guid userId) => state.RemoveAsync(Key(userId));

    private static string Key(Guid userId) => $"mfa_attempts_{userId}";
}
