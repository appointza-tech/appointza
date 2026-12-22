using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    /// <summary>
    /// Polls due drip sequence enrollments and sends the next template step.
    /// </summary>
    public class WhatsAppDripSequenceWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<WhatsAppDripSequenceWorker> _logger;
        private readonly WhatsAppCampaignWorkerOptions _options;

        public WhatsAppDripSequenceWorker(
            IServiceScopeFactory scopeFactory,
            IOptions<ApplicationEnvironment> settings,
            ILogger<WhatsAppDripSequenceWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _options = settings.Value.whatsapp?.campaign_worker ?? new WhatsAppCampaignWorkerOptions();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var pollMs = Math.Max(1000, _options.poll_interval_ms <= 0 ? 4000 : _options.poll_interval_ms);
            _logger.LogInformation(
                "WhatsApp drip sequence worker started (poll={PollMs}ms, batch={Batch})",
                pollMs,
                _options.recipient_batch_size);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<WhatsAppDripSequenceService>();
                    await service.ProcessCycleAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "WhatsApp drip sequence worker loop error");
                }

                try { await Task.Delay(pollMs, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}