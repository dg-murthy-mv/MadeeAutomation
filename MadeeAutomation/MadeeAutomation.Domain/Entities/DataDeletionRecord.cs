namespace MadeeAutomation.Domain.Entities;

/// <summary>
/// Proof that customer data was deleted: when, by whom, what (counts only) and why.
/// Holds NO customer details - the customer appears masked ("Messenger customer ...4821").
/// Kept after the deletion, so MadeeVision can answer "was my data deleted?".
/// </summary>
public class DataDeletionRecord
{
    public const string KindCustomer = "customer";   // one customer's request (Admin -> Customer data)
    public const string KindClient = "client";       // all customer data of a cancelled client (automatic)

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientConfigId { get; set; }

    public string Kind { get; set; } = KindCustomer;

    /// <summary>Masked, e.g. "Messenger customer ...4821", or "All customers" for a client.</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>What was removed, e.g. "12 messages, 3 bookings, 1 order".</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>Why: the request reference ("email 12 Dec from the customer") or "30 days after cancellation".</summary>
    public string? Note { get; set; }

    /// <summary>The admin's email, or "system" for the automatic deletion.</summary>
    public string DeletedBy { get; set; } = string.Empty;

    public DateTime DeletedAtUtc { get; set; } = DateTime.UtcNow;
}
