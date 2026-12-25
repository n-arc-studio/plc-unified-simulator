using Microsoft.Extensions.Logging;

namespace PLCUnifiedSimulator.Core;

/// <summary>
/// PLC通信プロトコルの基底クラスを提供します。
/// このクラスはPLCとの通信に必要な基本的な機能を実装し、
/// 各PLCプロトコル（三菱MC、オムロンFINSなど）の実装基盤となります。
/// </summary>
public abstract class PLCProtocolBase : IPLCProtocol, IDisposable, IAsyncDisposable
{
    protected bool _isConnected = false;
    protected bool _disposed = false;
    protected readonly ILogger _logger;

    /// <summary>
    /// プロトコル名を取得します
    /// </summary>
    public abstract string ProtocolName { get; }

    /// <summary>
    /// デフォルトのポート番号を取得します
    /// </summary>
    public abstract int DefaultPort { get; }

    /// <summary>
    /// ロガーインスタンスを取得します
    /// </summary>
    public ILogger Logger => _logger;

    /// <summary>
    /// PLCとの接続状態を取得します
    /// </summary>
    public bool IsConnected => _isConnected;

    /// <summary>
    /// 通信要求（読み取り・書き込み・接続）のタイムアウト。既定 5 秒。
    /// 0 以下の場合、タイムアウトによる打ち切りは行わず CancellationToken のみ有効 (#23)。
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// PLCProtocolBaseクラスの新しいインスタンスを初期化します
    /// </summary>
    /// <param name="logger">ログ出力に使用するロガーインスタンス</param>
    /// <exception cref="ArgumentNullException">loggerがnullの場合</exception>
    protected PLCProtocolBase(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// PLCにTCP接続します
    /// </summary>
    /// <param name="ipAddress">PLCのIPアドレス</param>
    /// <param name="port">接続ポート番号</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>接続成功の場合はtrue、失敗の場合はfalse</returns>
    public abstract Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLCにUDP接続します
    /// </summary>
    /// <param name="ipAddress">PLCのIPアドレス</param>
    /// <param name="port">接続ポート番号</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>接続成功の場合はtrue、失敗の場合はfalse</returns>
    public abstract Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLCとの接続を切断します
    /// </summary>
    /// <returns>切断処理の完了を表すTask</returns>
    public abstract Task DisconnectAsync();

    /// <summary>
    /// アドレス文字列をこのプロトコルの <see cref="PLCAddress"/> に変換します (#45)。
    /// 各プロトコル実装で独自形式（"D100" / "DM100" / "40001" / "DB1.DBD0" 等）を解釈します。
    /// </summary>
    /// <param name="addressString">アドレス文字列</param>
    /// <returns>解析されたアドレス</returns>
    /// <exception cref="ArgumentException">アドレス文字列が不正な場合</exception>
    public abstract PLCAddress ParseAddress(string addressString);

    /// <summary>
    /// PLCからデータを読み取ります
    /// </summary>
    /// <param name="address">読み取り対象のPLCアドレス</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>読み取り成功時はPLCDataオブジェクト、失敗時はnull</returns>
    public abstract Task<PLCData?> ReadAsync(PLCAddress address, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLCにデータを書き込みます
    /// </summary>
    /// <param name="address">書き込み対象のPLCアドレス</param>
    /// <param name="data">書き込むバイナリデータ</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>書き込み成功の場合はtrue、失敗の場合はfalse</returns>
    public abstract Task<bool> WriteAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLC からデータを読み取り、成功可否・データ・PLC から返されたエラーコードを含む結果を返します (#22)。
    /// </summary>
    /// <param name="address">読み取り対象の PLC アドレス</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>読み取り結果（成功可否・データ・エラーコード）</returns>
    public abstract Task<PLCReadResult> ReadWithResultAsync(PLCAddress address, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLC にデータを書き込み、成功可否・PLC から返されたエラーコードを含む結果を返します (#22)。
    /// </summary>
    /// <param name="address">書き込み対象の PLC アドレス</param>
    /// <param name="data">書き込むバイナリデータ</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>書き込み結果（成功可否・エラーコード）</returns>
    public abstract Task<PLCWriteResult> WriteWithResultAsync(PLCAddress address, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>
    /// 複数のPLCアドレスからデータを一括で読み取ります
    /// </summary>
    /// <param name="addresses">読み取り対象のPLCアドレスのコレクション</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>読み取りに成功したPLCDataオブジェクトのコレクション</returns>
    /// <remarks>
    /// このメソッドはデフォルト実装として、各アドレスを個別に読み取る処理を行います。
    /// 派生クラスでプロトコル固有の一括読み取り機能をサポートしている場合は、
    /// このメソッドをオーバーライドすることを推奨します。
    /// </remarks>
    public virtual async Task<IEnumerable<PLCData>> ReadMultipleAsync(IEnumerable<PLCAddress> addresses, CancellationToken cancellationToken = default)
    {
        var results = new List<PLCData>();
        foreach (var address in addresses)
        {
            _logger.LogDebug("複数読み取り: {DeviceType}{Address} (サイズ: {Size})", address.DeviceType, address.Address, address.Size);
            var data = await ReadAsync(address, cancellationToken);
            if (data != null)
            {
                results.Add(data);
                _logger.LogDebug("複数読み取り成功: {DeviceType}{Address}", address.DeviceType, address.Address);
            }
            else
            {
                _logger.LogWarning("複数読み取り失敗: {DeviceType}{Address}", address.DeviceType, address.Address);
            }
        }
        _logger.LogInformation("複数読み取り完了: {SuccessCount}/{TotalCount} 件成功", results.Count, addresses.Count());
        return results;
    }

    /// <summary>
    /// 複数のPLCアドレスにデータを一括で書き込みます
    /// </summary>
    /// <param name="data">書き込み対象のアドレスとデータのペアのコレクション</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>すべての書き込みが成功した場合はtrue、一部または全部が失敗した場合はfalse</returns>
    /// <remarks>
    /// このメソッドはデフォルト実装として、各アドレスに個別に書き込む処理を行います。
    /// 派生クラスでプロトコル固有の一括書き込み機能をサポートしている場合は、
    /// このメソッドをオーバーライドすることを推奨します。
    /// </remarks>
    public virtual async Task<bool> WriteMultipleAsync(IEnumerable<(PLCAddress Address, byte[] Data)> data, CancellationToken cancellationToken = default)
    {
        var totalCount = data.Count();
        var successCount = 0;

        foreach (var (address, bytes) in data)
        {
            _logger.LogDebug("複数書き込み: {DeviceType}{Address}, データサイズ: {DataSize} bytes", address.DeviceType, address.Address, bytes.Length);
            if (await WriteAsync(address, bytes, cancellationToken))
            {
                successCount++;
                _logger.LogDebug("複数書き込み成功: {DeviceType}{Address}", address.DeviceType, address.Address);
            }
            else
            {
                _logger.LogWarning("複数書き込み失敗: {DeviceType}{Address}", address.DeviceType, address.Address);
            }
        }

        var isAllSuccess = successCount == totalCount;
        _logger.LogInformation("複数書き込み完了: {SuccessCount}/{TotalCount} 件成功", successCount, totalCount);
        return isAllSuccess;
    }

    /// <summary>
    /// ユーザーの CancellationToken と <see cref="RequestTimeout"/> を統合した
    /// CancellationTokenSource を生成します。応答が無い場合の無限ブロックを防ぐための処理 (#23)。
    /// </summary>
    /// <param name="cancellationToken">呼び出し元のキャンセレーショントークン</param>
    /// <returns>タイムアウトとユーザーキャンセルの双方を反映する CancellationTokenSource（呼び出し元で破棄）</returns>
    protected CancellationTokenSource CreateTimeoutTokenSource(CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (RequestTimeout > TimeSpan.Zero)
        {
            cts.CancelAfter(RequestTimeout);
        }
        return cts;
    }

    /// <summary>
    /// リソースの解放を行います
    /// </summary>
    /// <param name="disposing">マネージドリソースも解放する場合はtrue</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                // 同期的な破棄コンテキスト（UI スレッド等）から呼ばれる可能性があるため、
                // Task.Run でスレッドプールに逃がして SynchronizationContext のデッドロックを回避し、
                // 一定時間で打ち切る。非同期で破棄できる側は DisposeAsync() の利用を推奨する。
                try
                {
                    var task = Task.Run(DisconnectAsync);
                    if (!task.Wait(TimeSpan.FromSeconds(5)))
                    {
                        _logger.LogWarning("DisconnectAsync がタイムアウトしました");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "DisconnectAsync の同期破棄中にエラーが発生しました");
                }
            }
            _disposed = true;
        }
    }

    /// <summary>
    /// リソースを解放します
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// リソースを非同期で解放します。可能な限りこちらの利用を推奨します。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            try
            {
                await DisconnectAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "DisconnectAsync 中にエラーが発生しました");
            }
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
