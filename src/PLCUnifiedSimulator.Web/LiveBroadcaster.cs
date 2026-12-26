using Microsoft.AspNetCore.SignalR;
using PLCUnifiedSimulator.Hosting;

namespace PLCUnifiedSimulator.Web;

/// <summary>
/// SignalR へのライブ配信を一元管理する (#33)。
/// ログ配信が SignalR 側のログを再帰的に誘発しないよう、スレッド単位の再入ガードを持つ。
/// </summary>
public sealed class LiveBroadcaster
{
    [ThreadStatic]
    private static bool _inBroadcast;

    private readonly IHubContext<LiveHub> _hub;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="hub">配信先ハブコンテキスト</param>
    public LiveBroadcaster(IHubContext<LiveHub> hub)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
    }

    /// <summary>
    /// ログエントリを全クライアントへ配信する。配信失敗は無視する（ログのループ防止）。
    /// </summary>
    /// <param name="entry">配信するログ</param>
    public void BroadcastLog(LogEntryDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (_inBroadcast)
        {
            return;
        }

        _inBroadcast = true;
        try
        {
            _ = _hub.Clients.All.SendAsync(LiveHub.LogMethod, entry);
        }
        catch (Exception ex)
        {
            // ここでもロガーを使わない（シンク→配信→ログの循環を避けるため）。
            System.Console.Error.WriteLine($"[live] ログ配信に失敗しました: {ex.Message}");
        }
        finally
        {
            _inBroadcast = false;
        }
    }

    /// <summary>
    /// 稼働統計を全クライアントへ配信する。
    /// </summary>
    /// <param name="stats">配信する統計</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public Task BroadcastStatsAsync(RuntimeStatsDto stats, CancellationToken cancellationToken) =>
        _hub.Clients.All.SendAsync(LiveHub.StatsMethod, stats, cancellationToken);

    /// <summary>
    /// シミュレータ一覧を全クライアントへ配信する。
    /// </summary>
    /// <param name="simulators">配信する一覧</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public Task BroadcastSimulatorsAsync(IReadOnlyList<RunningSimulatorInfo> simulators, CancellationToken cancellationToken) =>
        _hub.Clients.All.SendAsync(LiveHub.SimulatorsMethod, simulators, cancellationToken);
}
