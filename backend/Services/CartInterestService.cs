using System.Collections.Concurrent;

namespace Eden_Relics_BE.Services;

/// <summary>
/// Tracks how many active sessions have a product in their cart.
/// Entries expire after 30 minutes of inactivity.
/// </summary>
public class CartInterestService
{
    /// <summary>The site's own ids are about 20 characters; anything much longer isn't from the site.</summary>
    public const int MaxSessionIdLength = 64;

    /// <summary>Total entries held, so made-up sessions can't use up the server's memory.</summary>
    public const int MaxEntries = 10_000;

    private readonly ConcurrentDictionary<(Guid ProductId, string SessionId), DateTime> _interests = new();
    private static readonly TimeSpan Expiry = TimeSpan.FromMinutes(30);

    /// <summary>Record that a session has this product in their cart. Ignored once full of live entries.</summary>
    public void Add(Guid productId, string sessionId)
    {
        (Guid, string) key = (productId, sessionId);
        if (!_interests.ContainsKey(key) && _interests.Count >= MaxEntries)
        {
            RemoveExpired();
            if (_interests.Count >= MaxEntries)
            {
                return;
            }
        }
        _interests[key] = DateTime.UtcNow;
    }

    /// <summary>Record that a session removed this product from their cart.</summary>
    public void Remove(Guid productId, string sessionId)
    {
        _interests.TryRemove((productId, sessionId), out _);
    }

    /// <summary>Get the number of active sessions with this product in their cart.</summary>
    public int GetCount(Guid productId)
    {
        DateTime cutoff = DateTime.UtcNow - Expiry;
        return _interests.Count(entry => entry.Key.ProductId == productId && entry.Value >= cutoff);
    }

    private void RemoveExpired()
    {
        DateTime cutoff = DateTime.UtcNow - Expiry;
        foreach (KeyValuePair<(Guid ProductId, string SessionId), DateTime> entry in _interests)
        {
            if (entry.Value < cutoff)
            {
                _interests.TryRemove(entry);
            }
        }
    }
}
