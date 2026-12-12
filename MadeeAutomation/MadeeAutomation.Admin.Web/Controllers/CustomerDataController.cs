using System.Security.Claims;
using MadeeAutomation.Admin.Web.Models;
using MadeeAutomation.Application.Abstractions;
using MadeeAutomation.Domain.Entities;
using MadeeAutomation.Domain.Privacy;
using Microsoft.AspNetCore.Mvc;

namespace MadeeAutomation.Admin.Web.Controllers;

/// <summary>
/// Privacy requests (madeevision.com/Home/DataDeletion): find everything stored about one customer of a client
/// - by name, phone, or the chat id shown in the logs - and permanently delete it. Every deletion is recorded
/// (masked, counts only) so MadeeVision can confirm it to the customer and the business.
/// MadeeVision staff only: there is no [ClientPortal] on this controller, so client users get "Not allowed".
/// </summary>
public class CustomerDataController : Controller
{
    private readonly IClientRepository _clients;
    private readonly ICustomerDataRepository _data;
    private readonly ILogger<CustomerDataController> _logger;

    public CustomerDataController(IClientRepository clients, ICustomerDataRepository data, ILogger<CustomerDataController> logger)
    {
        _clients = clients;
        _data = data;
        _logger = logger;
    }

    public async Task<IActionResult> Index(Guid clientConfigId, string? q, CancellationToken cancellationToken = default)
    {
        var client = await _clients.GetWithWorkflowsAsync(clientConfigId, cancellationToken);
        if (client is null) return NotFound();

        var query = q?.Trim();
        var model = new CustomerDataPageModel
        {
            Client = client,
            Query = query,
            DeleteOnUtc = client.DataDeletedAtUtc is null ? DataRetention.DeleteOnUtc(client) : null,
            Records = await _data.GetRecordsAsync(client.Id, 50, cancellationToken)
        };
        if (query is { Length: >= 2 })
            model.Matches = await _data.SearchAsync(client.Id, query, 20, cancellationToken);
        else if (query is { Length: > 0 })
            TempData["Error"] = "Type at least 2 characters: a name, a phone number, or the customer id from the logs.";

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid clientConfigId, string? token, string? q, string? note, CancellationToken cancellationToken = default)
    {
        var client = await _clients.GetWithWorkflowsAsync(clientConfigId, cancellationToken);
        if (client is null) return NotFound();

        var key = CustomerKey.Parse(token);
        if (key is null)
        {
            TempData["Error"] = "That customer could not be read. Search again and use the Delete button next to them.";
            return RedirectToAction(nameof(Index), new { clientConfigId, q });
        }

        var counts = await _data.DeleteCustomerAsync(client.Id, key, cancellationToken);
        var subject = DataRetention.MaskedCustomer(key.Channel, key.CustomerId, key.Phone);
        var reason = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (reason is { Length: > 300 }) reason = reason[..300];

        await _data.AddRecordAsync(new DataDeletionRecord
        {
            ClientConfigId = client.Id,
            Kind = DataDeletionRecord.KindCustomer,
            Subject = subject,
            Summary = counts.Summary(),
            Note = reason,
            DeletedBy = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "unknown",
            DeletedAtUtc = DateTime.UtcNow
        }, cancellationToken);

        _logger.LogInformation("Customer data deleted for {Client}: {Subject} - {Summary}", client.ClientCode, subject, counts.Summary());
        TempData["Success"] = $"Deleted for {subject}: {counts.Summary()}. The deletion is recorded at the bottom of this page.";
        return RedirectToAction(nameof(Index), new { clientConfigId = client.Id, q });
    }
}
