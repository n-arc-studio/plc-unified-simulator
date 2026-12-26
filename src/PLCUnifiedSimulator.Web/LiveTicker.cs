using PLCUnifiedSimulator.Hosting;

namespace PLCUnifiedSimulator.Web;

/// <summary>
/// 稼働統計とシミュレータ一覧を定期的に配信するバックグラウンドサービス (#33)。
/// </summary>
public sealed class LiveTicker : BackgroundService
{
    private static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SimulatorsInterval = TimeSpan.FromSeconds(2);

    private readonly SimulatorManager _manager;
    private readonly LiveBroadcaster _broadcaster;
    private readonly ILogger<LiveTicker> _logger;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="manager">シミュレータマネージャ</param>
    /// <param name="broadcaster">配信者</param>
    /// <param name="logger">ロガー</param>
    public LiveTicker(SimulatorManager manager, LiveBroadcaster broadcaster, ILogger<LiveTicker> logger)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _broadcaster = broadcaster ?? throw new ArgumentNullException(nameof(broadcaster));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextStats = DateTimeOffset.UtcNow;
        var nextSimulators = DateTimeOffset.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTimeOffset.UtcNow;
            var delay = nextStats < nextSimulators ? nextStats - now : nextSimulators - now;
            if (delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            now = DateTimeOffset.UtcNow;

            if (now >= nextStats)
            {
                nextStats = now.Add(StatsInterval);
                try
                {
                    await _broadcaster.BroadcastStatsAsync(_manager.Stats(), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "統計の配信に失敗しました");
                }
            }

            if (DateTimeOffset.UtcNow >= nextSimulators)
            {
                nextSimulators = DateTimeOffset.UtcNow.Add(SimulatorsInterval);
                try
                {
                    await _broadcaster.BroadcastSimulatorsAsync(_manager.List(), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "シミュレータ一覧の配信に失敗しました");
                }
            }
        }
    }
}
