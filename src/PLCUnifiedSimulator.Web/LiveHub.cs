using Microsoft.AspNetCore.SignalR;

namespace PLCUnifiedSimulator.Web;

/// <summary>
/// ライブ配信の SignalR ハブ (#33)。
/// サーバー側から <c>log</c> / <c>stats</c> / <c>simulators</c> の 3 チャンネルを配信する。
/// クライアントは接続するだけで全チャンネルを受け取れる。
/// </summary>
public sealed class LiveHub : Hub
{
    /// <summary>ログエントリの配信先メソッド名。</summary>
    public const string LogMethod = "log";

    /// <summary>稼働統計の配信先メソッド名。</summary>
    public const string StatsMethod = "stats";

    /// <summary>シミュレータ一覧の配信先メソッド名。</summary>
    public const string SimulatorsMethod = "simulators";
}
