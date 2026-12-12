using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MadeeAutomation.Domain.Entities;

namespace MadeeAutomation.Application.Abstractions;

/// <summary>
/// One customer as the data knows them.
///   Chat customer:  Channel + CustomerId (LINE user id, WhatsApp number, Messenger PSID) - every table uses these.
///   Added by staff: Channel "" and no CustomerId - only bookings, found by phone (or name when there is no phone).
/// </summary>
public sealed record CustomerKey(string Channel, string? CustomerId, string? Phone, string? Name)
{
    [JsonIgnore]
    public bool IsChatCustomer => !string.IsNullOrWhiteSpace(CustomerId);

    /// <summary>The key as one form value (base64 JSON), so a "Delete" button can carry it.</summary>
    [JsonIgnore]
    public string Token =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this)));

    public static CustomerKey? Parse(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            var key = JsonSerializer.Deserialize<CustomerKey>(Encoding.UTF8.GetString(Convert.FromBase64String(token)));
            if (key is null) return null;
            // A staff-added customer needs a phone or a name, or "delete" would match every staff booking.
            if (!key.IsChatCustomer && string.IsNullOrWhiteSpace(key.Phone) && string.IsNullOrWhiteSpace(key.Name)) return null;
            return key with { Channel = key.Channel ?? "" };
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>How much is stored for one customer (or deleted for them).</summary>
public sealed record CustomerDataCounts(int Messages, int Runs, int Chats, int Bookings, int Ratings, int ReviewClicks, int Orders, int Waitlist)
{
    public static readonly CustomerDataCounts None = new(0, 0, 0, 0, 0, 0, 0, 0);

    public int Total => Messages + Runs + Chats + Bookings + ReviewClicks + Orders + Waitlist;

    public CustomerDataCounts Add(CustomerDataCounts o) => new(Messages + o.Messages, Runs + o.Runs, Chats + o.Chats,
        Bookings + o.Bookings, Ratings + o.Ratings, ReviewClicks + o.ReviewClicks, Orders + o.Orders, Waitlist + o.Waitlist);

    /// <summary>"12 messages, 3 bookings (1 with a rating), 1 order" - zeros left out.</summary>
    public string Summary()
    {
        var parts = new List<string>();
        void Part(int n, string one, string many) { if (n > 0) parts.Add($"{n:N0} {(n == 1 ? one : many)}"); }
        Part(Messages, "message", "messages");
        Part(Runs, "assistant log", "assistant logs");
        Part(Chats, "saved chat state", "saved chat states");
        if (Bookings > 0) parts.Add($"{Bookings:N0} {(Bookings == 1 ? "booking" : "bookings")}{(Ratings > 0 ? $" ({Ratings:N0} with a rating)" : "")}");
        Part(ReviewClicks, "review link tap", "review link taps");
        Part(Orders, "order", "orders");
        Part(Waitlist, "waitlist entry", "waitlist entries");
        return parts.Count == 0 ? "nothing stored" : string.Join(", ", parts);
    }
}

/// <summary>A customer found by a search on the Customer data page.</summary>
public sealed class CustomerMatch
{
    public CustomerKey Key { get; init; } = null!;
    public List<string> Names { get; init; } = new();
    public List<string> Phones { get; init; } = new();
    public CustomerDataCounts Counts { get; set; } = CustomerDataCounts.None;
    public DateTime? LastSeenUtc { get; set; }
}

/// <summary>
/// Finding and deleting customers' personal data (privacy requests and the 30-day rule after a client leaves).
/// Business setup - services, staff, menu, hours, plan and payments - is never touched here.
/// </summary>
public interface ICustomerDataRepository
{
    /// <summary>
    /// Customers of this client whose chat id, name or phone contains the text. Customers who chatted are
    /// grouped by channel + chat id; bookings typed in by staff are grouped by phone (or name).
    /// </summary>
    Task<List<CustomerMatch>> SearchAsync(Guid clientConfigId, string query, int max = 20, CancellationToken cancellationToken = default);

    /// <summary>What is stored for one customer right now.</summary>
    Task<CustomerDataCounts> CountAsync(Guid clientConfigId, CustomerKey key, CancellationToken cancellationToken = default);

    /// <summary>Permanently deletes everything stored about one customer of this client. Returns what was deleted.</summary>
    Task<CustomerDataCounts> DeleteCustomerAsync(Guid clientConfigId, CustomerKey key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Permanently deletes ALL customer data of a client (messages, logs, chats, bookings, ratings, review taps,
    /// orders, waitlist), clears its saved channel credentials and staff alert contacts, switches its workflows
    /// off and removes its portal logins. Business setup and payments stay.
    /// </summary>
    Task<CustomerDataCounts> DeleteAllCustomerDataAsync(Guid clientConfigId, CancellationToken cancellationToken = default);

    /// <summary>Clients set to Cancelled (with or without data left).</summary>
    Task<List<ClientConfig>> GetCancelledClientsAsync(CancellationToken cancellationToken = default);

    Task MarkDataDeletedAsync(Guid clientConfigId, DateTime deletedAtUtc, CancellationToken cancellationToken = default);

    Task AddRecordAsync(DataDeletionRecord record, CancellationToken cancellationToken = default);

    /// <summary>Newest first.</summary>
    Task<List<DataDeletionRecord>> GetRecordsAsync(Guid clientConfigId, int take = 50, CancellationToken cancellationToken = default);
}
