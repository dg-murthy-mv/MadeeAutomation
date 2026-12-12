using MadeeAutomation.Application.Abstractions;
using MadeeAutomation.Domain.Entities;
using MadeeAutomation.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MadeeAutomation.Infrastructure.Persistence.Repositories;

/// <summary>
/// Privacy: find and permanently delete customers' personal data. Deletes run as plain DELETE statements
/// (ExecuteDelete); the database's ON DELETE CASCADE removes order items and booking messages with their parents.
/// </summary>
public class CustomerDataRepository : ICustomerDataRepository
{
    private const int CandidateRows = 500;

    private readonly AutomationDbContext _db;

    public CustomerDataRepository(AutomationDbContext db) => _db = db;

    // ================= which rows belong to one customer =================

    private IQueryable<InboundEvent> Events(Guid clientId, CustomerKey key)
    {
        if (!key.IsChatCustomer) return _db.InboundEvents.Where(e => false);
        var channel = key.Channel;
        var id = key.CustomerId;
        return _db.InboundEvents.Where(e => e.ClientConfigId == clientId && e.Channel == channel && e.CustomerId == id);
    }

    private IQueryable<ExecutionLog> Runs(Guid clientId, CustomerKey key)
    {
        if (!key.IsChatCustomer) return _db.ExecutionLogs.Where(l => false);
        var channel = key.Channel;
        var id = key.CustomerId;
        return _db.ExecutionLogs.Where(l => l.ClientConfigId == clientId && l.CustomerId == id && (l.Channel == channel || l.Channel == null));
    }

    private IQueryable<Conversation> Chats(Guid clientId, CustomerKey key)
    {
        if (!key.IsChatCustomer) return _db.Conversations.Where(c => false);
        var channel = key.Channel;
        var id = key.CustomerId;
        return _db.Conversations.Where(c => c.ClientConfigId == clientId && c.Channel == channel && c.CustomerId == id);
    }

    private IQueryable<Booking> Bookings(Guid clientId, CustomerKey key)
    {
        if (key.IsChatCustomer)
        {
            var channel = key.Channel;
            var id = key.CustomerId;
            return _db.Bookings.Where(b => b.ClientConfigId == clientId && b.Channel == channel && b.CustomerId == id);
        }

        // Added by staff (walk-in / phone): no chat id - matched by the phone typed in, or the name when there was no phone.
        if (!string.IsNullOrWhiteSpace(key.Phone))
        {
            var phone = key.Phone;
            return _db.Bookings.Where(b => b.ClientConfigId == clientId && b.CustomerId == null && b.CustomerPhone == phone);
        }
        var name = key.Name;
        return _db.Bookings.Where(b => b.ClientConfigId == clientId && b.CustomerId == null && b.CustomerPhone == null && b.CustomerName == name);
    }

    private IQueryable<ReviewClick> ReviewClicks(Guid clientId, CustomerKey key)
    {
        var bookingIds = Bookings(clientId, key).Select(b => (Guid?)b.Id);
        return _db.ReviewClicks.Where(r => r.ClientConfigId == clientId && r.BookingId != null && bookingIds.Contains(r.BookingId));
    }

    private IQueryable<Order> Orders(Guid clientId, CustomerKey key)
    {
        if (!key.IsChatCustomer) return _db.Orders.Where(o => false);
        var channel = key.Channel;
        var id = key.CustomerId;
        return _db.Orders.Where(o => o.ClientConfigId == clientId && o.Channel == channel && o.CustomerId == id);
    }

    private IQueryable<WaitlistEntry> Waitlist(Guid clientId, CustomerKey key)
    {
        if (!key.IsChatCustomer) return _db.WaitlistEntries.Where(w => false);
        var channel = key.Channel;
        var id = key.CustomerId;
        return _db.WaitlistEntries.Where(w => w.ClientConfigId == clientId && w.Channel == channel && w.CustomerId == id);
    }

    // ================= search =================

    public async Task<List<CustomerMatch>> SearchAsync(Guid clientConfigId, string query, int max = 20, CancellationToken cancellationToken = default)
    {
        var q = (query ?? "").Trim();
        if (q.Length < 2) return new();

        // Phone numbers are typed many ways (0917..., +63 917..., 63917...): compare the last 9 digits.
        var digits = new string(q.Where(char.IsDigit).ToArray());
        string? tail = digits.Length >= 9 ? digits[^9..] : digits.Length >= 6 ? digits : null;
        var c = clientConfigId;

        var events = await _db.InboundEvents.AsNoTracking()
            .Where(e => e.ClientConfigId == c && e.CustomerId != null &&
                        (e.CustomerId.Contains(q) || (e.CustomerName != null && e.CustomerName.Contains(q)) ||
                         (tail != null && e.CustomerId.Contains(tail))))
            .OrderByDescending(e => e.ReceivedAtUtc)
            .Select(e => new { e.Channel, e.CustomerId, e.CustomerName, At = e.ReceivedAtUtc })
            .Take(CandidateRows)
            .ToListAsync(cancellationToken);

        var bookings = await _db.Bookings.AsNoTracking()
            .Where(b => b.ClientConfigId == c &&
                        ((b.CustomerId != null && (b.CustomerId.Contains(q) || (tail != null && b.CustomerId.Contains(tail)))) ||
                         (b.CustomerName != null && b.CustomerName.Contains(q)) ||
                         (tail != null && b.CustomerPhone != null && b.CustomerPhone.Replace(" ", "").Replace("-", "").Contains(tail))))
            .OrderByDescending(b => b.CreatedAtUtc)
            .Select(b => new { b.Channel, b.CustomerId, b.CustomerName, b.CustomerPhone, At = b.CreatedAtUtc })
            .Take(CandidateRows)
            .ToListAsync(cancellationToken);

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.ClientConfigId == c && o.CustomerId != null &&
                        (o.CustomerId.Contains(q) || (o.CustomerName != null && o.CustomerName.Contains(q)) ||
                         (tail != null && o.CustomerId.Contains(tail))))
            .OrderByDescending(o => o.CreatedAtUtc)
            .Select(o => new { o.Channel, o.CustomerId, o.CustomerName, At = o.CreatedAtUtc })
            .Take(CandidateRows)
            .ToListAsync(cancellationToken);

        var waiting = await _db.WaitlistEntries.AsNoTracking()
            .Where(w => w.ClientConfigId == c &&
                        (w.CustomerId.Contains(q) || (w.CustomerName != null && w.CustomerName.Contains(q)) ||
                         (tail != null && w.CustomerId.Contains(tail))))
            .OrderByDescending(w => w.CreatedAtUtc)
            .Select(w => new { w.Channel, w.CustomerId, w.CustomerName, At = w.CreatedAtUtc })
            .Take(CandidateRows)
            .ToListAsync(cancellationToken);

        var chats = await _db.Conversations.AsNoTracking()
            .Where(x => x.ClientConfigId == c && (x.CustomerId.Contains(q) || (tail != null && x.CustomerId.Contains(tail))))
            .Select(x => new { x.Channel, x.CustomerId, At = x.UpdatedAtUtc })
            .Take(CandidateRows)
            .ToListAsync(cancellationToken);

        // ---- group into customers ----
        var found = new Dictionary<string, CustomerMatch>(StringComparer.Ordinal);

        CustomerMatch Get(CustomerKey key)
        {
            var id = key.IsChatCustomer
                ? $"c|{key.Channel}|{key.CustomerId}"
                : $"s|{key.Phone}|{(string.IsNullOrWhiteSpace(key.Phone) ? key.Name : "")}";
            if (!found.TryGetValue(id, out var match))
            {
                match = new CustomerMatch { Key = key };
                found[id] = match;
            }
            return match;
        }

        void Seen(CustomerMatch match, string? name, string? phone, DateTime at)
        {
            if (!string.IsNullOrWhiteSpace(name) && !match.Names.Contains(name.Trim())) match.Names.Add(name.Trim());
            if (!string.IsNullOrWhiteSpace(phone) && !match.Phones.Contains(phone.Trim())) match.Phones.Add(phone.Trim());
            if (match.LastSeenUtc is null || at > match.LastSeenUtc) match.LastSeenUtc = at;
        }

        foreach (var e in events) Seen(Get(new CustomerKey(e.Channel, e.CustomerId, null, null)), e.CustomerName, null, e.At);
        foreach (var o in orders) Seen(Get(new CustomerKey(o.Channel, o.CustomerId, null, null)), o.CustomerName, null, o.At);
        foreach (var w in waiting) Seen(Get(new CustomerKey(w.Channel, w.CustomerId, null, null)), w.CustomerName, null, w.At);
        foreach (var x in chats) Seen(Get(new CustomerKey(x.Channel, x.CustomerId, null, null)), null, null, x.At);
        foreach (var b in bookings)
        {
            var key = !string.IsNullOrWhiteSpace(b.CustomerId)
                ? new CustomerKey(b.Channel, b.CustomerId, null, null)
                : new CustomerKey("", null, string.IsNullOrWhiteSpace(b.CustomerPhone) ? null : b.CustomerPhone,
                                  string.IsNullOrWhiteSpace(b.CustomerPhone) ? b.CustomerName : null);
            if (!key.IsChatCustomer && key.Phone is null && string.IsNullOrWhiteSpace(key.Name)) continue;
            Seen(Get(key), b.CustomerName, b.CustomerPhone, b.At);
        }

        var result = found.Values.OrderByDescending(m => m.LastSeenUtc).Take(max).ToList();
        foreach (var match in result) match.Counts = await CountAsync(clientConfigId, match.Key, cancellationToken);
        return result;
    }

    // ================= count / delete one customer =================

    public async Task<CustomerDataCounts> CountAsync(Guid clientConfigId, CustomerKey key, CancellationToken cancellationToken = default)
    {
        var bookings = Bookings(clientConfigId, key);
        return new CustomerDataCounts(
            Messages: await Events(clientConfigId, key).CountAsync(cancellationToken),
            Runs: await Runs(clientConfigId, key).CountAsync(cancellationToken),
            Chats: await Chats(clientConfigId, key).CountAsync(cancellationToken),
            Bookings: await bookings.CountAsync(cancellationToken),
            Ratings: await bookings.CountAsync(b => b.FeedbackRating != null, cancellationToken),
            ReviewClicks: await ReviewClicks(clientConfigId, key).CountAsync(cancellationToken),
            Orders: await Orders(clientConfigId, key).CountAsync(cancellationToken),
            Waitlist: await Waitlist(clientConfigId, key).CountAsync(cancellationToken));
    }

    public async Task<CustomerDataCounts> DeleteCustomerAsync(Guid clientConfigId, CustomerKey key, CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var c = clientConfigId;

        // Review taps first: they point at the bookings being deleted.
        var reviewClicks = await ReviewClicks(c, key).ExecuteDeleteAsync(cancellationToken);
        var ratings = await Bookings(c, key).CountAsync(b => b.FeedbackRating != null, cancellationToken);
        var bookings = await Bookings(c, key).ExecuteDeleteAsync(cancellationToken);      // + BookingMessages (cascade)
        var waitlist = await Waitlist(c, key).ExecuteDeleteAsync(cancellationToken);
        var orders = await Orders(c, key).ExecuteDeleteAsync(cancellationToken);          // + OrderItems (cascade)
        var chats = await Chats(c, key).ExecuteDeleteAsync(cancellationToken);
        var runs = await Runs(c, key).ExecuteDeleteAsync(cancellationToken);
        var messages = await Events(c, key).ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return new CustomerDataCounts(messages, runs, chats, bookings, ratings, reviewClicks, orders, waitlist);
    }

    // ================= a whole client =================

    public async Task<CustomerDataCounts> DeleteAllCustomerDataAsync(Guid clientConfigId, CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var c = clientConfigId;

        var reviewClicks = await _db.ReviewClicks.Where(r => r.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var ratings = await _db.Bookings.CountAsync(b => b.ClientConfigId == c && b.FeedbackRating != null, cancellationToken);
        var bookings = await _db.Bookings.Where(b => b.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var waitlist = await _db.WaitlistEntries.Where(w => w.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var orders = await _db.Orders.Where(o => o.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var chats = await _db.Conversations.Where(x => x.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var runs = await _db.ExecutionLogs.Where(l => l.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);
        var messages = await _db.InboundEvents.Where(e => e.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);

        // No way back in: channel tokens and secrets, staff alert contacts, workflows, portal logins.
        await _db.ClientConfigs
            .Where(x => x.Id == c)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.IntegrationSettingsJson, "{}")
                .SetProperty(x => x.StaffAlertEmail, (string?)null)
                .SetProperty(x => x.StaffAlertLineUserId, (string?)null)
                .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
        await _db.WorkflowDefinitions
            .Where(w => w.ClientConfigId == c && w.IsEnabled)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsEnabled, false), cancellationToken);
        await _db.AdminUsers.Where(u => u.ClientConfigId == c).ExecuteDeleteAsync(cancellationToken);   // + reset tokens (cascade)

        await tx.CommitAsync(cancellationToken);
        return new CustomerDataCounts(messages, runs, chats, bookings, ratings, reviewClicks, orders, waitlist);
    }

    public Task<List<ClientConfig>> GetCancelledClientsAsync(CancellationToken cancellationToken = default) =>
        _db.ClientConfigs.AsNoTracking()
            .Where(x => x.Status == ClientStatus.Cancelled)
            .OrderBy(x => x.ClientName)
            .ToListAsync(cancellationToken);

    public Task MarkDataDeletedAsync(Guid clientConfigId, DateTime deletedAtUtc, CancellationToken cancellationToken = default) =>
        _db.ClientConfigs
            .Where(x => x.Id == clientConfigId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DataDeletedAtUtc, (DateTime?)deletedAtUtc), cancellationToken);

    public async Task AddRecordAsync(DataDeletionRecord record, CancellationToken cancellationToken = default)
    {
        _db.DataDeletionRecords.Add(record);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<List<DataDeletionRecord>> GetRecordsAsync(Guid clientConfigId, int take = 50, CancellationToken cancellationToken = default) =>
        _db.DataDeletionRecords.AsNoTracking()
            .Where(r => r.ClientConfigId == clientConfigId)
            .OrderByDescending(r => r.DeletedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
}
