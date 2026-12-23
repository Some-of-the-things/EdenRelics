namespace Eden_Relics_BE.Data.Entities;

/// <summary>
/// Short-lived data every web machine must see: half-finished passkey sign-ins, attempt counts.
/// Not a <see cref="BaseEntity"/>: expired rows are simply deleted.
/// </summary>
public class SharedStateEntry
{
    public required string Key { get; set; }
    public string? Value { get; set; }
    public int Count { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}
