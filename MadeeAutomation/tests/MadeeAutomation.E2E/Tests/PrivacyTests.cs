using System.Text.RegularExpressions;
using MadeeAutomation.E2E.Infrastructure;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace MadeeAutomation.E2E.Tests;

/// <summary>
/// Privacy (what madeevision.com/Home/Privacy and /Home/DataDeletion promise):
///   - Admin -> client -> Customer data finds one customer by name, phone or chat id and permanently deletes
///     everything stored about them, leaving other customers alone; the deletion is recorded, masked.
///   - A client cancelled 30+ days ago has all its customer data deleted automatically, with its credentials
///     and portal logins; MadeeVision gets a reminder 7 days before and a confirmation after.
///   - Cancelling a client starts the 30-day clock; setting it back to Active stops it.
/// World: privacyspa (Maria on Messenger, Jose on LINE, a walk-in "Maria Santos" with a phone),
/// gonesalon (cancelled 31 days ago), leavingsalon (cancelled 25 days ago). Runs in order T130 -> T133.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PrivacyTests : PageTest
{
    private static TestDatabase Db => GlobalSetup.Db;

    public override BrowserNewContextOptions ContextOptions() => new() { BaseURL = GlobalSetup.Settings.AdminUrl };

    private async Task SignInAsync(string email, string password)
    {
        Page.Dialog += async (_, dialog) => await dialog.AcceptAsync();   // the "Permanently delete?" confirm
        await AdminSession.SignInAsync(Page, email, password);
    }

    /// <summary>Rows for one customer in every table that holds customer data.</summary>
    private static async Task<Dictionary<string, int>> CustomerRowsAsync(Guid clientId, string customerId)
    {
        var result = new Dictionary<string, int>();
        foreach (var table in new[] { "InboundEvents", "ExecutionLogs", "Conversations", "Bookings", "Orders", "WaitlistEntries" })
            result[table] = await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.{table} WHERE ClientConfigId = @c AND CustomerId = @u",
                ("@c", clientId), ("@u", customerId));
        return result;
    }

    /// <summary>Rows of a whole client in every table that holds customer data.</summary>
    private static async Task<Dictionary<string, int>> ClientRowsAsync(Guid clientId)
    {
        var result = new Dictionary<string, int>();
        foreach (var table in new[] { "InboundEvents", "ExecutionLogs", "Conversations", "Bookings", "Orders", "WaitlistEntries", "ReviewClicks", "BookingMessages" })
            result[table] = await Db.ScalarAsync<int>($"SELECT COUNT(*) FROM dbo.{table} WHERE ClientConfigId = @c", ("@c", clientId));
        result["OrderItems"] = await Db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.OrderItems i JOIN dbo.Orders o ON o.Id = i.OrderId WHERE o.ClientConfigId = @c", ("@c", clientId));
        return result;
    }

    [Test]
    public async Task T130_Customer_data_page_finds_and_deletes_one_customer_only()
    {
        await SignInAsync(World.AdminEmail, World.AdminPassword);
        await Page.GotoAsync($"/Clients/Details/{World.PrivacySpa.Id}");
        await Page.ClickAsync("[data-testid=customer-data]");
        await Expect(Page).ToHaveURLAsync(new Regex("/CustomerData"));
        await Expect(Page.Locator("[data-testid=customer-search-form]")).ToBeVisibleAsync();

        // "maria" finds the Messenger customer and the walk-in with the same name.
        await Page.FillAsync("[data-testid=customer-search]", "maria");
        await Page.ClickAsync("[data-testid=customer-search-go]");
        await Expect(Page.Locator("[data-testid=customer-match]")).ToHaveCountAsync(2);

        var maria = Page.Locator($"[data-testid=customer-match][data-customer='{World.PrivacyMariaId}']");
        await Expect(maria.Locator("[data-testid=customer-names]")).ToHaveTextAsync("Maria Santos");
        await Expect(maria.Locator("[data-testid=customer-counts]")).ToHaveTextAsync(
            "2 messages, 1 assistant log, 1 saved chat state, 1 booking (1 with a rating), 1 review link tap, 1 order, 1 waitlist entry");
        var walkIn = Page.Locator("[data-testid=customer-match]", new() { HasText = "Added by staff" });
        await Expect(walkIn.Locator("[data-testid=customer-counts]")).ToHaveTextAsync("1 booking");

        // Delete the Messenger customer, with the request reference.
        await maria.Locator("[data-testid=delete-note]").FillAsync("Email from Maria, 12 Dec 2026");
        await maria.Locator("[data-testid=delete-customer]").ClickAsync();
        await Expect(Page.Locator("[data-testid=alert-success]")).ToContainTextAsync(
            "Deleted for Messenger customer ...4821: 2 messages, 1 assistant log, 1 saved chat state, 1 booking (1 with a rating), 1 review link tap, 1 order, 1 waitlist entry");

        // Gone from every table...
        var mariaRows = await CustomerRowsAsync(World.PrivacySpa.Id, World.PrivacyMariaId);
        Assert.That(mariaRows.Values.Sum(), Is.EqualTo(0), string.Join(", ", mariaRows.Select(r => $"{r.Key}={r.Value}")));
        // ...with the booking's feedback message, review tap and the order's items (only Jose's are left).
        var spa = await ClientRowsAsync(World.PrivacySpa.Id);
        Assert.That(spa["BookingMessages"], Is.EqualTo(1), "Jose's feedback message only");
        Assert.That(spa["ReviewClicks"], Is.EqualTo(1), "Jose's review tap only");
        Assert.That(spa["OrderItems"], Is.EqualTo(1), "Jose's order item only");

        // Jose (LINE) and the walk-in are untouched.
        var jose = await CustomerRowsAsync(World.PrivacySpa.Id, World.PrivacyJoseId);
        Assert.That(jose["InboundEvents"], Is.EqualTo(2));
        Assert.That(jose["Bookings"], Is.EqualTo(1));
        Assert.That(jose["Orders"], Is.EqualTo(1));
        Assert.That(await Db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Bookings WHERE ClientConfigId = @c AND CustomerPhone = @p",
            ("@c", World.PrivacySpa.Id), ("@p", World.PrivacyWalkInPhone)), Is.EqualTo(1));

        // The record proves it without keeping who it was.
        var record = Page.Locator("[data-testid=deletion-record]").First;
        await Expect(record).ToContainTextAsync("Messenger customer ...4821");
        await Expect(record).ToContainTextAsync("Email from Maria, 12 Dec 2026");
        await Expect(record).ToContainTextAsync(World.AdminEmail);
        await Expect(record).Not.ToContainTextAsync(World.PrivacyMariaId);
        var stored = (await Db.RowsAsync("SELECT Kind, Subject, Summary FROM dbo.DataDeletionRecords WHERE ClientConfigId = @c",
            ("@c", World.PrivacySpa.Id))).Single();
        Assert.That(stored["Kind"], Is.EqualTo("customer"));
        Assert.That((string)stored["Subject"]!, Does.Not.Contain("psid-maria"));

        // Searching again finds only the walk-in.
        await Page.FillAsync("[data-testid=customer-search]", "maria");
        await Page.ClickAsync("[data-testid=customer-search-go]");
        await Expect(Page.Locator("[data-testid=customer-match]")).ToHaveCountAsync(1);
        await Expect(Page.Locator("[data-testid=customer-match]")).ToContainTextAsync("Added by staff");
    }

    [Test]
    public async Task T131_A_walk_in_is_found_by_phone_and_clients_cannot_open_the_page()
    {
        await SignInAsync(World.AdminEmail, World.AdminPassword);

        // Typed differently from how staff saved it ("0917 123 4567").
        await Page.GotoAsync($"/CustomerData?clientConfigId={World.PrivacySpa.Id}&q={Uri.EscapeDataString("+63 917 123 4567")}");
        await Expect(Page.Locator("[data-testid=customer-match]")).ToHaveCountAsync(1);
        await Expect(Page.Locator("[data-testid=customer-match]")).ToContainTextAsync("Added by staff");
        await Page.ClickAsync("[data-testid=delete-customer]");
        await Expect(Page.Locator("[data-testid=alert-success]")).ToContainTextAsync("Deleted for Customer ...4567: 1 booking");
        Assert.That(await Db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Bookings WHERE ClientConfigId = @c AND CustomerPhone = @p",
            ("@c", World.PrivacySpa.Id), ("@p", World.PrivacyWalkInPhone)), Is.EqualTo(0));

        // Nothing found: told so, nothing to delete.
        await Page.GotoAsync($"/CustomerData?clientConfigId={World.PrivacySpa.Id}&q=nobody-like-this");
        await Expect(Page.Locator("[data-testid=customer-none]")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-testid=delete-customer]")).ToHaveCountAsync(0);

        // A client's own portal user never gets this page.
        await Page.Context.ClearCookiesAsync();
        await AdminSession.SignInAsync(Page, World.SpaPortalEmail, World.PortalPassword);
        var response = await Page.GotoAsync($"/CustomerData?clientConfigId={World.Spa.Id}&q=a");
        Assert.That(response!.Status, Is.EqualTo(403));
    }

    [Test]
    public async Task T132_Cancelled_31_days_ago_its_customer_data_is_deleted_automatically()
    {
        var deletedAt = await Eventually.GetAsync(
            () => Db.ScalarAsync<DateTime?>("SELECT DataDeletedAtUtc FROM dbo.ClientConfigs WHERE Id = @id", ("@id", World.GoneSalon.Id)),
            d => d.HasValue, 20000, "gonesalon's customer data to be deleted");
        Assert.That(deletedAt, Is.Not.Null);

        var rows = await ClientRowsAsync(World.GoneSalon.Id);
        Assert.That(rows.Values.Sum(), Is.EqualTo(0), string.Join(", ", rows.Select(r => $"{r.Key}={r.Value}")));

        // No way back in: credentials, alert contacts, workflows and the portal login are gone; the client itself stays.
        var client = (await Db.RowsAsync("SELECT IntegrationSettingsJson, StaffAlertEmail, StaffAlertLineUserId, ClientName FROM dbo.ClientConfigs WHERE Id = @id",
            ("@id", World.GoneSalon.Id))).Single();
        Assert.That(client["IntegrationSettingsJson"], Is.EqualTo("{}"));
        Assert.That(client["StaffAlertEmail"], Is.Null);
        Assert.That(client["StaffAlertLineUserId"], Is.Null);
        Assert.That(client["ClientName"], Is.EqualTo("E2E Gone Salon"));
        Assert.That(await Db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.WorkflowDefinitions WHERE ClientConfigId = @c AND IsEnabled = 1",
            ("@c", World.GoneSalon.Id)), Is.EqualTo(0));
        Assert.That(await Db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.AdminUsers WHERE Email = @e", ("@e", World.GoneSalonPortalEmail)), Is.EqualTo(0));

        var record = (await Db.RowsAsync("SELECT Kind, Subject, Summary, DeletedBy FROM dbo.DataDeletionRecords WHERE ClientConfigId = @c",
            ("@c", World.GoneSalon.Id))).Single();
        Assert.That(record["Kind"], Is.EqualTo("client"));
        Assert.That(record["Subject"], Is.EqualTo("All customers"));
        Assert.That(record["DeletedBy"], Is.EqualTo("system"));
        Assert.That((string)record["Summary"]!, Does.StartWith("2 messages, 1 assistant log, 1 saved chat state, 1 booking (1 with a rating)"));

        // MadeeVision is told.
        var mail = await Eventually.GetAsync(() => Task.FromResult(Mailbox.To(World.BillingEmail)),
            m => m.Any(x => x.Subject == "Customer data deleted: E2E Gone Salon"), 15000, "the deletion email");
        Assert.That(mail.First(x => x.Subject == "Customer data deleted: E2E Gone Salon").Body, Does.Contain("2 messages"));

        // Admin shows it on the client and on its Customer data page.
        await SignInAsync(World.AdminEmail, World.AdminPassword);
        await Page.GotoAsync($"/Clients/Details/{World.GoneSalon.Id}");
        await Expect(Page.Locator("[data-testid=retention-done]")).ToBeVisibleAsync();
        await Page.GotoAsync($"/CustomerData?clientConfigId={World.GoneSalon.Id}");
        await Expect(Page.Locator("[data-testid=deletion-record][data-kind=client]")).ToContainTextAsync("All customers");
    }

    [Test]
    public async Task T133_Cancelled_25_days_ago_MadeeVision_is_reminded_and_setting_it_active_stops_the_clock()
    {
        var mail = await Eventually.GetAsync(() => Task.FromResult(Mailbox.To(World.BillingEmail)),
            m => m.Any(x => x.Subject.StartsWith("E2E Leaving Salon: customer data will be deleted on")), 15000, "the reminder email");
        Assert.That(mail.Count(x => x.Subject.StartsWith("E2E Leaving Salon: customer data will be deleted on")), Is.EqualTo(1), "sent once");

        // Nothing deleted yet.
        Assert.That((await ClientRowsAsync(World.LeavingSalon.Id))["InboundEvents"], Is.EqualTo(2));
        Assert.That(await Db.ScalarAsync<DateTime?>("SELECT DataDeletedAtUtc FROM dbo.ClientConfigs WHERE Id = @id", ("@id", World.LeavingSalon.Id)), Is.Null);

        await SignInAsync(World.AdminEmail, World.AdminPassword);
        await Page.GotoAsync($"/Clients/Details/{World.LeavingSalon.Id}");
        await Expect(Page.Locator("[data-testid=retention-warning]")).ToContainTextAsync("will be permanently deleted on");

        // The client comes back: Active stops the clock.
        await Page.GotoAsync($"/Clients/Edit/{World.LeavingSalon.Id}");
        await Page.SelectOptionAsync("#Status", "2");   // Active
        await Page.ClickAsync("[data-testid=save-client]");
        await Expect(Page.Locator("[data-testid=alert-success]")).ToContainTextAsync("Client saved");
        await Expect(Page.Locator("[data-testid=retention-warning]")).ToHaveCountAsync(0);
        Assert.That(await Db.ScalarAsync<DateTime?>("SELECT CancelledAtUtc FROM dbo.ClientConfigs WHERE Id = @id", ("@id", World.LeavingSalon.Id)), Is.Null);

        // Cancelled again: a fresh 30 days from today.
        await Page.GotoAsync($"/Clients/Edit/{World.LeavingSalon.Id}");
        await Page.SelectOptionAsync("#Status", "4");   // Cancelled
        await Page.ClickAsync("[data-testid=save-client]");
        await Expect(Page.Locator("[data-testid=retention-warning]")).ToBeVisibleAsync();
        var cancelledAt = await Db.ScalarAsync<DateTime?>("SELECT CancelledAtUtc FROM dbo.ClientConfigs WHERE Id = @id", ("@id", World.LeavingSalon.Id));
        Assert.That(cancelledAt, Is.Not.Null);
        Assert.That((DateTime.UtcNow - cancelledAt!.Value).TotalMinutes, Is.LessThan(5));
        await Waits.QuietPeriodAsync();
        Assert.That((await ClientRowsAsync(World.LeavingSalon.Id))["InboundEvents"], Is.EqualTo(2), "still 30 days to go");

        // Back to Active, so the client ends the run as it started the day.
        await Page.GotoAsync($"/Clients/Edit/{World.LeavingSalon.Id}");
        await Page.SelectOptionAsync("#Status", "2");
        await Page.ClickAsync("[data-testid=save-client]");
        await Expect(Page.Locator("[data-testid=alert-success]")).ToContainTextAsync("Client saved");
    }
}
