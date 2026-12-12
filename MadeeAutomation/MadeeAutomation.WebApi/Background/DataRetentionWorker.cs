using MadeeAutomation.Application.Privacy;

namespace MadeeAutomation.WebApi.Background;

/// <summary>
/// Deletes the customer data of clients cancelled 30+ days ago, and reminds MadeeVision 7 days before
/// (see DataRetentionRunner). Checks every DataRetention:PollMinutes (default 360 = every 6 hours);
/// tests use DataRetention:PollSeconds. Off when Scheduler:Enabled or DataRetention:Enabled is false.
/// Two WebApi copies are safe: a deleted client is marked, and the reminder is claimed before it is sent.
/// </summary>
public class DataRetentionWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DataRetentionWorker> _logger;
    private readonly TimeSpan _pollInterval;
    private readonly bool _enabled;

    public DataRetentionWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<DataRetentionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var seconds = configuration.GetValue<int?>("DataRetention:PollSeconds");
        _pollInterval = seconds is > 0
            ? TimeSpan.FromSeconds(Math.Clamp(seconds.Value, 1, 3600))
            : TimeSpan.FromMinutes(Math.Clamp(configuration.GetValue("DataRetention:PollMinutes", 360), 5, 1440));
        _enabled = configuration.GetValue("Scheduler:Enabled", true) && configuration.GetValue("DataRetention:Enabled", true);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_enabled)
        {
            _logger.LogWarning("Data retention is switched off - cancelled clients' customer data will NOT be deleted automatically");
            return;
        }
        await Task.Yield();

        using var timer = new PeriodicTimer(_pollInterval);
        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<DataRetentionRunner>().RunAsync(stoppingToken);
                if (result.Deleted > 0 || result.Warned > 0)
                    _logger.LogInformation("Data retention: deleted {Deleted} client(s), sent {Warned} reminder(s)", result.Deleted, result.Warned);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Data retention failed - trying again in {Poll}", _pollInterval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
