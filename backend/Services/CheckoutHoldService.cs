using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Eden_Relics_BE.Services;

/// <summary>
/// Pieces held for one buyer, so nobody else can check out with them. Stock is one-of-one, so this
/// is what stops two people paying for the same piece. Two kinds of hold:
/// <list type="bullet">
/// <item>Automatic: while a buyer is on Stripe's payment page, until it closes.</item>
/// <item>Admin: an admin keeps a piece for a named customer (by email) for a set time.</item>
/// </list>
/// The buyer a piece is held for can always check out with it.
/// </summary>
public interface ICheckoutHoldService
{
    /// <summary>Every held piece, with when its hold ends (the later one, if both kinds apply).</summary>
    Task<Dictionary<Guid, DateTime>> ActiveHoldsAsync();

    /// <summary>
    /// Pieces among <paramref name="productIds"/> held for someone other than this buyer, with when
    /// each hold ends.
    /// </summary>
    Task<Dictionary<Guid, DateTime>> HeldByOthersAsync(IEnumerable<Guid> productIds, Guid? userId, string? buyerEmail);
}

public class CheckoutHoldService(IRepository<Order> orders, IRepository<Product> products) : ICheckoutHoldService
{
    /// <summary>How long Stripe's payment page stays open, and so how long a piece is held. Stripe's minimum.</summary>
    public static readonly TimeSpan HoldLength = TimeSpan.FromMinutes(30);

    public async Task<Dictionary<Guid, DateTime>> ActiveHoldsAsync()
    {
        DateTime now = DateTime.UtcNow;
        List<(Guid ProductId, DateTime Until)> rows = [];

        var checkoutHolds = await orders.Query()
            .Where(o => o.Status == "Pending" && o.CheckoutExpiresAtUtc > now)
            .SelectMany(o => o.Items.Select(i => new { i.ProductId, Until = o.CheckoutExpiresAtUtc!.Value }))
            .ToListAsync();
        rows.AddRange(checkoutHolds.Select(h => (h.ProductId, h.Until)));

        var adminHolds = await products.Query()
            .Where(p => p.HeldForEmail != null && p.HeldUntilUtc > now)
            .Select(p => new { p.Id, Until = p.HeldUntilUtc!.Value })
            .ToListAsync();
        rows.AddRange(adminHolds.Select(h => (h.Id, h.Until)));

        return Latest(rows);
    }

    public async Task<Dictionary<Guid, DateTime>> HeldByOthersAsync(IEnumerable<Guid> productIds, Guid? userId, string? buyerEmail)
    {
        List<Guid> ids = productIds.Distinct().ToList();
        string? email = Normalise(buyerEmail);
        DateTime now = DateTime.UtcNow;
        List<(Guid ProductId, DateTime Until)> rows = [];

        var checkoutHolds = await orders.Query()
            .Where(o => o.Status == "Pending" && o.CheckoutExpiresAtUtc > now)
            .Where(o => !(userId != null && o.UserId == userId))
            .Where(o => !(email != null && o.GuestEmail == email))
            .Where(o => !(email != null && o.User != null && o.User.Email.ToLower() == email))
            .SelectMany(o => o.Items
                .Where(i => ids.Contains(i.ProductId))
                .Select(i => new { i.ProductId, Until = o.CheckoutExpiresAtUtc!.Value }))
            .ToListAsync();
        rows.AddRange(checkoutHolds.Select(h => (h.ProductId, h.Until)));

        var adminHolds = await products.Query()
            .Where(p => ids.Contains(p.Id) && p.HeldForEmail != null && p.HeldUntilUtc > now)
            .Where(p => email == null || p.HeldForEmail != email)
            .Select(p => new { p.Id, Until = p.HeldUntilUtc!.Value })
            .ToListAsync();
        rows.AddRange(adminHolds.Select(h => (h.Id, h.Until)));

        return Latest(rows);
    }

    public static string? Normalise(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static Dictionary<Guid, DateTime> Latest(IEnumerable<(Guid ProductId, DateTime Until)> rows) =>
        rows.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Max(r => r.Until));
}
