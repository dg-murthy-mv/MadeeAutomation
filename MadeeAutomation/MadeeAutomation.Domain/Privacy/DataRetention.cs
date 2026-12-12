using MadeeAutomation.Domain.Entities;
using MadeeAutomation.Domain.Enums;

namespace MadeeAutomation.Domain.Privacy;

/// <summary>
/// What the privacy policy promises (madeevision.com/Home/Privacy, section 3b): a business's customer
/// data is kept while it uses MadeeAutomation and permanently deleted within 30 days after it stops.
/// "Stops" = MadeeVision sets the client's Status to Cancelled; the clock starts then.
/// </summary>
public static class DataRetention
{
    /// <summary>Days between cancelling a client and deleting its customer data. The policy says "within 30 days".</summary>
    public const int DaysAfterCancel = 30;

    /// <summary>MadeeVision gets a reminder email this many days before the deletion.</summary>
    public const int WarnDaysBefore = 7;

    /// <summary>When this client's customer data will be (or was due to be) deleted. Null = not cancelled.</summary>
    public static DateTime? DeleteOnUtc(ClientConfig client) =>
        client.Status == ClientStatus.Cancelled && client.CancelledAtUtc is { } cancelled
            ? cancelled.AddDays(DaysAfterCancel)
            : null;

    /// <summary>Due now: cancelled long enough ago and not deleted yet.</summary>
    public static bool IsDue(ClientConfig client, DateTime utcNow) =>
        client.DataDeletedAtUtc is null && DeleteOnUtc(client) is { } due && due <= utcNow;

    /// <summary>
    /// A customer id as it may appear in a log: channel plus the last 4 characters only,
    /// so the record proves what was deleted without keeping who it was.
    /// </summary>
    public static string MaskedCustomer(string? channel, string? customerId, string? phone)
    {
        var where = Channels.Normalize(channel) is { } c ? Channels.DisplayName(c) + " customer" : "Customer";
        var id = !string.IsNullOrWhiteSpace(customerId) ? customerId : phone;
        if (string.IsNullOrWhiteSpace(id)) return where + " (added by staff)";
        var tail = id.Length <= 4 ? new string('*', id.Length) : id[^4..];
        return $"{where} ...{tail}";
    }
}
