using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace PLCUnifiedSimulator.Core;

/// <summary>
/// 監視中の読み取りエラーを通知するためのイベント引数 (#30)。
/// </summary>
public sealed class PLCMonitorErrorEventArgs : EventArgs
{
    /// <summary>読み取りに失敗したアドレス</summary>
    public PLCAddress Address { get; }

    /// <summary>PLC から返されたエラーコード（通信失敗時は 0）</summary>
    public ushort ErrorCode { get; }

    /// <summary>エラーの説明</summary>
    public string Message { get; }

    /// <summary>通信失敗時に捕捉された例外（PLC エラーコードによる失敗の場合は null）</summary>
    public Exception? Exception { get; }

    /// <summary>
    /// <see cref="PLCMonitorErrorEventArgs"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    public PLCMonitorErrorEventArgs(PLCAddress address, ushort errorCode, string message, Exception? exception = null)
    {
        Address = address;
        ErrorCode = errorCode;
        Message = message;
        Exception = exception;
    }
}

/// <summary>
/// 指定アドレス群を周期読み取りし、前回値との差分を検知して通知する監視 API (#30)。
/// SCADA 的なポーリングや「値が変わったら反応する」ロジックの検証に使用する。
/// </summary>
public interface IPLCMonitor : IAsyncDisposable
{
    /// <summary>
    /// 監視中の読み取りエラー。監視ループは例外で落ちず、リトライを継続する (#30)。
    /// </summary>
    event EventHandler<PLCMonitorErrorEventArgs>? ReadError;

    /// <summary>
    /// 指定アドレス群を <paramref name="interval"/> でポーリングし、前回通知値から変化したアドレスを
    /// <paramref name="onChange"/> で呼び出す。初回ポーリングでは現在値が通知され、以降は変化時のみ通知する。
    /// 返り値の <see cref="IDisposable.Dispose"/> で監視を停止する。
    /// </summary>
    /// <param name="addresses">監視対象のアドレス群</param>
    /// <param name="interval">ポーリング間隔（0 より大きい値）</param>
    /// <param name="onChange">値が変化したときに呼ばれるコールバック</param>
    /// <returns>監視を停止するための <see cref="IDisposable"/></returns>
    IDisposable Watch(IEnumerable<PLCAddress> addresses, TimeSpan interval, Func<PLCData, Task> onChange);

    /// <summary>
    /// 指定アドレス群を <paramref name="interval"/> でポーリングし、変化したデータを非同期で流す。
    /// </summary>
    /// <param name="addresses">監視対象のアドレス群</param>
    /// <param name="interval">ポーリング間隔（0 より大きい値）</param>
    /// <param name="cancellationToken">監視を停止するためのトークン</param>
    IAsyncEnumerable<PLCData> ObserveAsync(IEnumerable<PLCAddress> addresses, TimeSpan interval, CancellationToken cancellationToken = default);
}

/// <summary>
/// <see cref="IPLCMonitor"/> の既定実装。PeriodicTimer と CancellationToken で周期ポーリングし、
/// バイト列比較による差分検知、読み取り失敗時のエラー通知（無視しない）を行う (#30)。
/// </summary>
public sealed class PLCMonitor : IPLCMonitor
{
    private readonly IPLCProtocol _protocol;
    private readonly ILogger _logger;
    private readonly List<MonitorSubscription> _subscriptions = new();
    private readonly object _lock = new();
    private bool _disposed;

    /// <inheritdoc />
    public event EventHandler<PLCMonitorErrorEventArgs>? ReadError;

    /// <summary>
    /// <see cref="PLCMonitor"/> クラスの新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="protocol">読み取りに使用するプロトコル（接続済みであること）</param>
    /// <param name="logger">ログ出力に使用するロガー</param>
    /// <exception cref="ArgumentNullException">いずれかが null の場合</exception>
    public PLCMonitor(IPLCProtocol protocol, ILogger logger)
    {
        _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public IDisposable Watch(IEnumerable<PLCAddress> addresses, TimeSpan interval, Func<PLCData, Task> onChange)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        ArgumentNullException.ThrowIfNull(onChange);
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "監視間隔は 0 より大きい値を指定してください。");
        }

        ObjectDisposedException.ThrowIf(_disposed, this);

        var subscription = new MonitorSubscription(this, addresses.ToList(), interval, onChange);
        lock (_lock)
        {
            _subscriptions.Add(subscription);
        }

        return subscription;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<PLCData> ObserveAsync(IEnumerable<PLCAddress> addresses, TimeSpan interval, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "監視間隔は 0 より大きい値を指定してください。");
        }

        var list = addresses.ToList();
        var last = new Dictionary<string, byte[]>();
        using var timer = new PeriodicTimer(interval);
        while (!cancellationToken.IsCancellationRequested)
        {
            bool hasNext;
            try
            {
                hasNext = await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }

            if (!hasNext)
            {
                yield break;
            }

            var changed = await PollOnceAsync(list, last, cancellationToken).ConfigureAwait(false);
            foreach (var data in changed)
            {
                yield return data;
            }
        }
    }

    /// <summary>
    /// 1 回のポーリングを実行し、前回値から変化したデータを返す。読み取り失敗はエラー通知して無視（リトライ継続）する。
    /// </summary>
    private async Task<List<PLCData>> PollOnceAsync(List<PLCAddress> addresses, Dictionary<string, byte[]> last, CancellationToken cancellationToken)
    {
        var changed = new List<PLCData>();
        foreach (var address in addresses)
        {
            try
            {
                var result = await _protocol.ReadWithResultAsync(address, cancellationToken).ConfigureAwait(false);
                if (!result.Success)
                {
                    // PLC からエラーが返された → 通知してこのアドレスはスキップ (#30)
                    RaiseError(address, result.ErrorCode, result.ErrorMessage ?? "読み取りに失敗しました", null);
                    continue;
                }

                var bytes = result.Data ?? Array.Empty<byte>();
                var key = address.ToString();
                if (last.TryGetValue(key, out var previous) && previous.AsSpan().SequenceEqual(bytes))
                {
                    continue; // 前回通知値と同一 → 変化なし
                }

                // 初回は前回通知値がないため現在値を通知し、以降は前回通知値との差分のみ通知する
                last[key] = bytes;
                changed.Add(new PLCData(address, bytes));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 正常な終了
            }
            catch (Exception ex)
            {
                // 監視中に PLC が停止・切断されても例外で落とさず、エラー通知してリトライ継続 (#30)
                RaiseError(address, PLCErrorCode.NoError, ex.Message, ex);
            }
        }

        return changed;
    }

    private void RaiseError(PLCAddress address, ushort errorCode, string message, Exception? exception)
    {
        _logger.LogWarning("監視中の読み取りエラー: {Address} - {Message}", address, message);
        try
        {
            ReadError?.Invoke(this, new PLCMonitorErrorEventArgs(address, errorCode, message, exception));
        }
        catch (Exception ex)
        {
            // イベントハンドラ内の例外で監視ループを壊さない
            _logger.LogError(ex, "ReadError ハンドラ内で例外が発生しました");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        List<MonitorSubscription> toDispose;
        lock (_lock)
        {
            toDispose = _subscriptions.ToList();
            _subscriptions.Clear();
        }

        foreach (var subscription in toDispose)
        {
            await subscription.DisposeAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// すべての監視を同期的に停止する便宜メソッド。バックグラウンドループの完了を待機する。
    /// </summary>
    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// <see cref="Watch"/> が返す監視サブスクリプション。バックグラウンドで周期ポーリングし、Dispose で停止する。
    /// </summary>
    private sealed class MonitorSubscription : IDisposable
    {
        private readonly PLCMonitor _owner;
        private readonly List<PLCAddress> _addresses;
        private readonly TimeSpan _interval;
        private readonly Func<PLCData, Task> _onChange;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loopTask;
        private bool _disposed;

        public MonitorSubscription(PLCMonitor owner, List<PLCAddress> addresses, TimeSpan interval, Func<PLCData, Task> onChange)
        {
            _owner = owner;
            _addresses = addresses;
            _interval = interval;
            _onChange = onChange;
            _loopTask = Task.Run(RunAsync);
        }

        private async Task RunAsync()
        {
            var last = new Dictionary<string, byte[]>();
            using var timer = new PeriodicTimer(_interval);
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    bool hasNext;
                    try
                    {
                        hasNext = await timer.WaitForNextTickAsync(_cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    if (!hasNext)
                    {
                        break;
                    }

                    var changed = await _owner.PollOnceAsync(_addresses, last, _cts.Token).ConfigureAwait(false);
                    foreach (var data in changed)
                    {
                        try
                        {
                            await _onChange(data).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            // onChange 内の例外で監視ループを壊さない
                            _owner._logger.LogError(ex, "onChange ハンドラ内で例外が発生しました: {Address}", data.Address);
                        }
                    }
                }
            }
            finally
            {
                lock (_owner._lock)
                {
                    _owner._subscriptions.Remove(this);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _cts.Cancel();
            try
            {
                _loopTask.Wait(TimeSpan.FromSeconds(5));
            }
            catch
            {
                // 待機中の例外は無視（監視は既に停止している）
            }

            _cts.Dispose();
            GC.SuppressFinalize(this);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _cts.Cancel();
            try
            {
                await _loopTask.ConfigureAwait(false);
            }
            catch
            {
                // 監視は既に停止している
            }

            _cts.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
