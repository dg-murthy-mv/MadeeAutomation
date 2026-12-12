using MadeeAutomation.Application.Abstractions;
using MadeeAutomation.Domain.Entities;

namespace MadeeAutomation.Admin.Web.Models;

/// <summary>Admin -> client -> Customer data: find one customer's data, delete it, and the record of deletions.</summary>
public class CustomerDataPageModel
{
    public ClientConfig Client { get; set; } = null!;

    /// <summary>What was searched for (name, phone, or the chat id from the logs).</summary>
    public string? Query { get; set; }

    public List<CustomerMatch> Matches { get; set; } = new();

    public List<DataDeletionRecord> Records { get; set; } = new();

    /// <summary>Set when the client is cancelled: when all its customer data is deleted.</summary>
    public DateTime? DeleteOnUtc { get; set; }

    public bool Searched => !string.IsNullOrWhiteSpace(Query);
}
