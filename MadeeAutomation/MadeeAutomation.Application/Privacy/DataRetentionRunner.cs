using System.Globalization;
using MadeeAutomation.Application.Abstractions;
using MadeeAutomation.Domain.Entities;
using MadeeAutomation.Domain.Privacy;
using MadeeAutomation.Domain.Regional;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MadeeAutomation.Application.Privacy;

/// <summary>
/// Keeps the privacy policy's promise: a cancelled client's customer data is permanently deleted
/// DataRetention.DaysAfterCancel (30) days after it was cancelled.
///   - 7 days before: MadeeVision (Billing:NotifyEmail) gets a reminder, once.
///   - On the day: everything customers sent or booked is deleted, the client's channel credentials and
///     portal logins are removed, a DataDeletionRecord is written, and MadeeVision gets a confirmation.
/// Run by DataRetentionWorker (WebApi). Setting the client back to Trial/Active before then stops it.
/// </summary>
public class DataRetentionRunner
{
    private readonly ICustomerDataRepository _data;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IEmailSender _email;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;
    private readonly ILogger<DataRetentionRunner> _logger;

    public DataRetentionRunner(ICustomerDataRepository data, ISubscriptionRepository subscriptions, IEmailSender email,
        IConfiguration configuration, TimeProvider time, ILogger<DataRetentionRunner> logger)
    {
        _data = data;
        _subscriptions = subscriptions;
        _email = email;
        _configuration = configuration;
        _time = time;
        _logger = logger;
    }

    public sealed record RunResult(int Deleted, int Warned);

    public async Task<RunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var notifyTo = _configuration["Billing:NotifyEmail"];
        int deleted = 0, warned = 0;

        foreach (var client in await _data.GetCancelledClientsAsync(cancellationToken))
        {
            if (client.DataDeletedAtUtc is not null || DataRetention.DeleteOnUtc(client) is not { } due) continue;
            try
            {
                if (due <= now)
                {
                    var counts = await _data.DeleteAllCustomerDataAsync(client.Id, cancellationToken);
                    await _data.MarkDataDeletedAsync(client.Id, now, cancellationToken);
                    await _data.AddRecordAsync(new DataDeletionRecord
                    {
                        ClientConfigId = client.Id,
                        Kind = DataDeletionRecord.KindClient,
                        Subject = "All customers",
                        Summary = Trim(counts.Summary() + "; channel credentials and portal logins removed", 500),
                        Note = $"Automatic: {DataRetention.DaysAfterCancel} days after the client was cancelled on {LocalDate(client.CancelledAtUtc!.Value, client)}",
                        DeletedBy = "system",
                        DeletedAtUtc = now
                    }, cancellationToken);
                    deleted++;
                    _logger.LogInformation("Deleted all customer data of cancelled client {Client}: {Summary}", client.ClientCode, counts.Summary());

                    await NotifyAsync(notifyTo, $"Customer data deleted: {client.ClientName}",
                        $"Hello,\n\n{client.ClientName} ({client.ClientCode}) was cancelled on {LocalDate(client.CancelledAtUtc!.Value, client)}. " +
                        $"As the privacy policy promises, its customer data has now been permanently deleted:\n{counts.Summary()}.\n\n" +
                        "Its channel credentials (LINE / WhatsApp / Messenger tokens) and portal logins were removed and its workflows switched off. " +
                        "Services, staff, menu, hours and payment records are kept.\n\n" +
                        "The deletion is recorded on the client's Customer data page in Admin.", cancellationToken);
                }
                else if (due - now <= TimeSpan.FromDays(DataRetention.WarnDaysBefore) && !string.IsNullOrWhiteSpace(notifyTo) && _email.IsConfigured)
                {
                    // Once per cancellation: the key carries the cancellation time.
                    var key = "datadelete-warn:" + client.CancelledAtUtc!.Value.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
                    if (!await _subscriptions.TryClaimNoticeAsync(client.Id, key, cancellationToken)) continue;

                    var sent = await _email.SendAsync(notifyTo, $"{client.ClientName}: customer data will be deleted on {LocalDate(due, client)}",
                        $"Hello,\n\n{client.ClientName} ({client.ClientCode}) was cancelled on {LocalDate(client.CancelledAtUtc.Value, client)}.\n" +
                        $"On {LocalDate(due, client)} all its customer data (messages, bookings, orders, ratings) will be permanently deleted, " +
                        "as the privacy policy promises.\n\n" +
                        "If the client is coming back, set its status to Trial or Active in Admin before then and nothing is deleted.",
                        cancellationToken);
                    if (sent.Success) warned++;
                    else await _subscriptions.ReleaseNoticeAsync(client.Id, key, CancellationToken.None);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Data retention for {Client} failed - will try again", client.ClientCode);
            }
        }

        return new RunResult(deleted, warned);
    }

    private async Task NotifyAsync(string? to, string subject, string body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(to) || !_email.IsConfigured) return;
        var result = await _email.SendAsync(to, subject, body, cancellationToken);
        if (!result.Success) _logger.LogWarning("Data deletion email to {To} failed: {Error}", to, result.Error);
    }

    private static string LocalDate(DateTime utc, ClientConfig client) =>
        LocalTime.ToLocal(utc, client.TimeZoneId).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static string Trim(string text, int max) => text.Length <= max ? text : text[..max];
}
