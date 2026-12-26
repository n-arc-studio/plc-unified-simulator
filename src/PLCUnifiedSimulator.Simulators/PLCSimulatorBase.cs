using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;

namespace PLCUnifiedSimulator.Simulators;

/// <summary>
/// PLCシミュレータの基底クラスを提供します。
/// このクラスはPLC通信プロトコルのシミュレーションに必要な基本的な機能を実装し、
/// 各PLCプロトコル（三菱MC、オムロンFINSなど）のシミュレータ実装基盤となります。
/// </summary>
public abstract class PLCSimulatorBase : IPLCSimulator, IDisposable, IAsyncDisposable
{
    protected readonly ConcurrentDictionary<string, byte[]> _deviceMemory = new();
    private readonly ConcurrentDictionary<string, IDeviceBehavior> _behaviors = new();
    private CancellationTokenSource? _tickCancellationTokenSource;
    private Task? _tickTask;
    protected TcpListener? _tcpListener;
    protected UdpClient? _udpListener;
    protected bool _isRunning = false;
    protected bool _isTcpRunning = false;
    protected bool _isUdpRunning = false;
    protected CancellationTokenSource? _cancellationTokenSource;
    protected readonly object _lockObject = new();
    protected readonly ILogger _logger;
    private bool _disposed = false;
    private int _activeConnections;
    private long _readOps;
    private long _writeOps;

    /// <summary>
    /// 使用するPLC通信プロトコルを取得します
    /// </summary>
    public abstract IPLCProtocol Protocol { get; }

    /// <summary>
    /// ロガーインスタンスを取得します
    /// </summary>
    public ILogger Logger => _logger;

    /// <summary>
    /// シミュレータの実行状態を取得します
    /// </summary>
    public bool IsRunning => _isRunning;

    /// <summary>
    /// TCP シミュレータが実際にバインドしたポート番号。port 0 指定で獲得したエフェメラルポートを参照できる (#26)。未起動時は 0。
    /// </summary>
    public int TcpPort { get; protected set; }

    /// <summary>
    /// UDP シミュレータが実際にバインドしたポート番号。port 0 指定で獲得したエフェメラルポートを参照できる (#26)。未起動時は 0。
    /// </summary>
    public int UdpPort { get; protected set; }

    /// <summary>
    /// 現在接続中の TCP クライアント数 (#33)。GUI の接続数表示に使用する。
    /// </summary>
    public int ActiveConnections => Volatile.Read(ref _activeConnections);

    /// <summary>
    /// 起動からのデバイス読み取り回数 (#33)。スループット算出に使用する。
    /// </summary>
    public long ReadOperations => Interlocked.Read(ref _readOps);

    /// <summary>
    /// 起動からのデバイス書き込み回数 (#33)。スループット算出に使用する。
    /// </summary>
    public long WriteOperations => Interlocked.Read(ref _writeOps);

    /// <summary>
    /// タイマ・カウンタの自動動作を有効にするか (#27)。
    /// false にすると従来どおり静的メモリのみ（コイルを書いても現在値・接点は変化しない）。
    /// </summary>
    public bool AutoActionEnabled { get; set; } = true;

    /// <summary>
    /// 自動動作の分解能（ミリ秒）(#27)。既定 10ms。
    /// </summary>
    public int TimerResolutionMs { get; set; } = 10;

    /// <summary>
    /// PLCSimulatorBaseクラスの新しいインスタンスを初期化します
    /// </summary>
    /// <param name="logger">ログ出力に使用するロガーインスタンス。nullの場合はNullLoggerを使用します。</param>
    protected PLCSimulatorBase(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger<PLCSimulatorBase>.Instance;
    }

    /// <summary>
    /// TCPサーバーを開始し、PLCクライアントからの接続を待機します
    /// </summary>
    /// <param name="port">TCPサーバーがリッスンするポート番号</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>サーバー開始処理の完了を表すTask</returns>
    /// <exception cref="Exception">サーバー開始に失敗した場合</exception>
    public virtual async Task StartAsync(int port, CancellationToken cancellationToken = default)
    {
        if (_isRunning)
        {
            _logger.LogWarning("TCPシミュレータは既に実行中です");
            return;
        }

        try
        {
            _logger.LogInformation("TCPシミュレータの開始を開始します: ポート {Port}", port);
            _cancellationTokenSource = new CancellationTokenSource();
            _tcpListener = new TcpListener(IPAddress.Any, port);
            _tcpListener.Start();
            TcpPort = ((IPEndPoint)_tcpListener.LocalEndpoint).Port; // port 0 指定時は実際に獲得されたポート (#26)
            _isRunning = true;

            _logger.LogInformation("{ProtocolName} TCPシミュレータがポート {Port} で開始されました", Protocol.ProtocolName, port);

            // クライアント接続を待機
            _ = Task.Run(async () => await AcceptClientsAsync(_cancellationTokenSource.Token), cancellationToken);
            _isTcpRunning = true;

            // デバイス挙動（タイマ・カウンタ）のティックループを開始 (#27)
            StartBehaviorTickLoop();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TCPシミュレータの開始に失敗しました: ポート {Port}", port);
            await StopAsync();
        }
    }

    /// <summary>
    /// UDPサーバーを開始し、PLCクライアントからのUDPパケットを待機します
    /// </summary>
    /// <param name="port">UDPサーバーがリッスンするポート番号</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>サーバー開始処理の完了を表すTask</returns>
    /// <exception cref="Exception">サーバー開始に失敗した場合</exception>
    public virtual async Task StartUdpAsync(int port, CancellationToken cancellationToken = default)
    {
        if (_isUdpRunning)
        {
            _logger.LogWarning("UDPシミュレータは既に実行中です");
            return;
        }

        try
        {
            _logger.LogInformation("UDPシミュレータの開始を開始します: ポート {Port}", port);
            _cancellationTokenSource ??= new CancellationTokenSource();
            _udpListener = new UdpClient(port);
            UdpPort = ((IPEndPoint)_udpListener.Client.LocalEndPoint!).Port; // port 0 指定時は実際に獲得されたポート (#26)
            _isUdpRunning = true;
            _isRunning = true;

            _logger.LogInformation("{ProtocolName} UDPシミュレータがポート {Port} で開始されました", Protocol.ProtocolName, port);

            // UDP クライアント接続を待機
            _ = Task.Run(async () => await AcceptUdpClientsAsync(_cancellationTokenSource.Token), cancellationToken);

            // デバイス挙動のティックループを開始 (#27)
            StartBehaviorTickLoop();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "UDPシミュレータの開始に失敗しました: ポート {Port}", port);
            await StopAsync();
        }
    }

    /// <summary>
    /// TCPとUDPの両方のサーバーを開始します
    /// </summary>
    /// <param name="tcpPort">TCPサーバーがリッスンするポート番号</param>
    /// <param name="udpPort">UDPサーバーがリッスンするポート番号</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>サーバー開始処理の完了を表すTask</returns>
    public virtual async Task StartBothAsync(int tcpPort, int udpPort, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("TCP/UDP両方のシミュレータを開始します: TCPポート {TcpPort}, UDPポート {UdpPort}", tcpPort, udpPort);
        await StartAsync(tcpPort, cancellationToken);
        await StartUdpAsync(udpPort, cancellationToken);
        _logger.LogInformation("TCP/UDP両方のシミュレータが開始されました");
    }

    /// <summary>
    /// シミュレータを停止します
    /// </summary>
    /// <returns>停止処理の完了を表すTask</returns>
    public virtual async Task StopAsync()
    {
        if (!_isRunning)
        {
            _logger.LogWarning("シミュレータは既に停止しています");
            return;
        }

        _logger.LogInformation("シミュレータの停止を開始します");
        lock (_lockObject)
        {
            _isRunning = false;
            _cancellationTokenSource?.Cancel();
            _tcpListener?.Stop();
            _udpListener?.Close();
        }

        // デバイス挙動のティックループを停止 (#27)
        StopBehaviorTickLoop();

        _logger.LogInformation("{ProtocolName} シミュレータが停止されました", Protocol.ProtocolName);
        await Task.CompletedTask;
    }

    /// <summary>
    /// 指定されたPLCアドレスにデバイス値を設定します
    /// </summary>
    /// <param name="address">値を設定するPLCアドレス</param>
    /// <param name="value">設定するバイナリ値</param>
    /// <exception cref="ArgumentNullException">valueがnullの場合</exception>
    public virtual void SetDeviceValue(PLCAddress address, byte[] value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value), "デバイス値にnullは設定できません");
        }

        Interlocked.Increment(ref _writeOps);

        var key = $"{address.DeviceType}{address.Address}";
        _deviceMemory[key] = value;
        _logger.LogInformation("デバイス {DeviceKey} に値 {Value} を設定しました", key, BitConverter.ToString(value));

        // 挙動デバイス（コイル TC/CC）への書き込みを挙動へディスパッチ (#27)
        if (AutoActionEnabled)
        {
            DispatchDeviceBehavior(address, value);
        }
    }

    /// <summary>
    /// 指定されたPLCアドレスからデバイス値を取得します
    /// </summary>
    /// <param name="address">値を取得するPLCアドレス</param>
    /// <returns>デバイス値のバイナリデータ。値が存在しない場合はnull</returns>
    public virtual byte[]? GetDeviceValue(PLCAddress address)
    {
        Interlocked.Increment(ref _readOps);

        var key = $"{address.DeviceType}{address.Address}";
        if (_deviceMemory.TryGetValue(key, out var value))
        {
            _logger.LogDebug("デバイス {DeviceKey} の値を取得しました: {Value}", key, value != null ? BitConverter.ToString(value) : "null");
            return value;
        }
        _logger.LogDebug("デバイス {DeviceKey} の値が見つかりません", key);
        return null;
    }

    /// <summary>
    /// JSON シナリオファイルを読み込み、デバイス初期値として適用します (#28)。
    /// </summary>
    /// <param name="path">シナリオファイルのパス</param>
    public virtual async Task LoadScenarioAsync(string path)
    {
        var scenario = await Task.Run(() => ScenarioIO.LoadScenario(path));
        ScenarioIO.ApplyScenario(this, scenario);
        _logger.LogInformation("シナリオ '{Name}' を読み込みました ({Count} デバイス): {Path}",
            scenario.Name, scenario.Devices.Count, path);
    }

    /// <summary>
    /// 現在のデバイス値をシナリオファイルとして保存します (#28)。
    /// </summary>
    /// <param name="path">保存先パス</param>
    /// <param name="name">シナリオ名（省略時は "scenario"）</param>
    public virtual async Task SaveScenarioAsync(string path, string? name = null)
    {
        var scenario = CaptureCurrentState(name ?? "scenario");
        await Task.Run(() => ScenarioIO.SaveScenario(path, scenario));
        _logger.LogInformation("シナリオを保存しました ({Count} デバイス): {Path}", scenario.Devices.Count, path);
    }

    /// <summary>
    /// 実行後の全デバイス値をスナップショットとして保存します (#28)。
    /// </summary>
    /// <param name="path">保存先パス</param>
    /// <param name="name">スナップショット名（省略時はタイムスタンプ付き）</param>
    public virtual async Task SaveSnapshotAsync(string path, string? name = null)
    {
        var snapshot = CaptureCurrentState(name ?? $"snapshot-{DateTime.Now:yyyyMMdd-HHmmss}");
        await Task.Run(() => ScenarioIO.SaveScenario(path, snapshot));
        _logger.LogInformation("スナップショットを保存しました ({Count} デバイス): {Path}", snapshot.Devices.Count, path);
    }

    /// <summary>
    /// 現在のメモリ内容を <see cref="SimulationScenario"/> に写像します。
    /// </summary>
    private SimulationScenario CaptureCurrentState(string name)
    {
        var scenario = new SimulationScenario
        {
            Name = name,
            Protocol = Protocol.ProtocolName,
        };

        foreach (var (key, bytes) in _deviceMemory)
        {
            var match = Regex.Match(key, "^([A-Za-z]+)(\\d+)$");
            if (!match.Success)
            {
                continue;
            }

            var type = match.Groups[1].Value;
            var address = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            scenario.Devices.Add(ScenarioDevice.FromBytes(type, address, bytes));
        }

        return scenario;
    }

    /// <summary>
    /// タイマの設定値を明示的に指定します (#27)。未指定時はコイル ON 時点の TN 値が設定値になります。
    /// </summary>
    public void SetTimerPreset(int number, int preset)
    {
        var behavior = (TimerBehavior)_behaviors.GetOrAdd($"TC{number}", _ => new TimerBehavior(number));
        behavior.SetPreset(preset);
    }

    /// <summary>
    /// カウンタの設定値を指定します (#27)。
    /// </summary>
    public void SetCounterPreset(int number, int preset)
    {
        var behavior = (CounterBehavior)_behaviors.GetOrAdd($"CC{number}", _ => new CounterBehavior(number));
        behavior.SetPreset(preset);
    }

    /// <summary>
    /// 全デバイス挙動の OnTick を 1 回進めます (#27)。テストや手動駆動用。
    /// 自動動作が無効な場合は何もしません。
    /// </summary>
    public void TickOnce()
    {
        if (!AutoActionEnabled)
        {
            return;
        }

        TickBehaviorsCore(Resolution);
    }

    private TimeSpan Resolution => TimeSpan.FromMilliseconds(TimerResolutionMs > 0 ? TimerResolutionMs : 10);

    private void DispatchDeviceBehavior(PLCAddress address, byte[] value)
    {
        switch (address.DeviceType)
        {
            case "TC":
                ((TimerBehavior)_behaviors.GetOrAdd($"TC{address.Address}", _ => new TimerBehavior(address.Address)))
                    .OnWrite(this, address, value);
                break;
            case "CC":
                ((CounterBehavior)_behaviors.GetOrAdd($"CC{address.Address}", _ => new CounterBehavior(address.Address)))
                    .OnWrite(this, address, value);
                break;
        }
    }

    private void TickBehaviorsCore(TimeSpan elapsed)
    {
        foreach (var behavior in _behaviors.Values)
        {
            try
            {
                behavior.OnTick(this, elapsed);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "デバイス挙動の OnTick でエラーが発生しました");
            }
        }
    }

    private void StartBehaviorTickLoop()
    {
        if (!AutoActionEnabled || _tickTask != null)
        {
            return;
        }

        _tickCancellationTokenSource = new CancellationTokenSource();
        var token = _tickCancellationTokenSource.Token;
        _tickTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(Resolution);
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    TickBehaviorsCore(Resolution);
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "デバイス挙動のティックループが異常終了しました");
            }
        }, token);
    }

    private void StopBehaviorTickLoop()
    {
        _tickCancellationTokenSource?.Cancel();
        _tickCancellationTokenSource?.Dispose();
        _tickCancellationTokenSource = null;
        _tickTask = null;
    }

    /// <summary>
    /// TCPクライアントからの接続を処理します
    /// </summary>
    /// <param name="client">接続されたTCPクライアント</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>クライアント処理の完了を表すTask</returns>
    protected abstract Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken);

    /// <summary>
    /// UDPパケットを処理します
    /// </summary>
    /// <param name="data">受信したUDPパケットのデータ</param>
    /// <param name="remoteEndPoint">パケットの送信元エンドポイント</param>
    /// <param name="cancellationToken">キャンセレーショントークン</param>
    /// <returns>パケット処理の完了を表すTask</returns>
    protected abstract Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken);

    private async Task AcceptClientsAsync(CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("TCPクライアント接続の待機を開始します");
            while (!cancellationToken.IsCancellationRequested && _tcpListener != null)
            {
                var tcpClient = await _tcpListener.AcceptTcpClientAsync();
                var remoteEndPoint = tcpClient.Client.RemoteEndPoint;
                Interlocked.Increment(ref _activeConnections);
                _logger.LogInformation("TCPクライアント {RemoteEndPoint} が接続されました（接続中: {Active}）", remoteEndPoint, ActiveConnections);

                // 各クライアントを独立したタスクで処理
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await HandleClientAsync(tcpClient, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "TCPクライアント {RemoteEndPoint} の処理中にエラーが発生しました", remoteEndPoint);
                    }
                    finally
                    {
                        tcpClient?.Close();
                        var remaining = Interlocked.Decrement(ref _activeConnections);
                        _logger.LogInformation("TCPクライアント {RemoteEndPoint} が切断されました（接続中: {Active}）", remoteEndPoint, remaining);
                    }
                }, cancellationToken);
            }
        }
        catch (ObjectDisposedException)
        {
            // リスナーが停止されたときの正常な終了
            _logger.LogInformation("TCPクライアント受け入れが停止されました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TCPクライアント受け入れ中にエラーが発生しました");
        }
    }

    private async Task AcceptUdpClientsAsync(CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("UDPパケット受信の待機を開始します");
            var buffer = new byte[1024];
            while (!cancellationToken.IsCancellationRequested && _udpListener != null)
            {
                var result = await _udpListener.ReceiveAsync();
                _logger.LogDebug("UDPパケットを受信しました: {RemoteEndPoint}, サイズ: {Size} bytes", result.RemoteEndPoint, result.Buffer.Length);

                // UDP パケットを独立したタスクで処理
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await HandleUdpPacketAsync(result.Buffer, result.RemoteEndPoint, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "UDPパケット {RemoteEndPoint} の処理中にエラーが発生しました", result.RemoteEndPoint);
                    }
                }, cancellationToken);
            }
        }
        catch (ObjectDisposedException)
        {
            // リスナーが停止されたときの正常な終了
            _logger.LogInformation("UDPパケット受け入れが停止されました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "UDPパケット受け入れ中にエラーが発生しました");
        }
    }

    /// <summary>
    /// エラーコードに基づいてエラー応答を作成します
    /// </summary>
    /// <param name="errorCode">エラーコード</param>
    /// <returns>エラー応答のバイナリデータ</returns>
    /// <remarks>
    /// このメソッドは基本的な実装を提供します。派生クラスでプロトコル固有のエラー応答を
    /// 作成する場合は、このメソッドをオーバーライドしてください。
    /// </remarks>
    protected byte[] CreateErrorResponse(ushort errorCode)
    {
        // 基本的なエラー応答フレーム（プロトコル固有でオーバーライド）
        return BitConverter.GetBytes(errorCode);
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
                // 同期的な破棄コンテキストから呼ばれる可能性があるため、Task.Run でスレッドプールに
                // 逃がしてデッドロックを回避し、一定時間で打ち切る。非同期側は DisposeAsync() を推奨。
                try
                {
                    var task = Task.Run(StopAsync);
                    if (!task.Wait(TimeSpan.FromSeconds(5)))
                    {
                        _logger.LogWarning("StopAsync がタイムアウトしました");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "StopAsync の同期破棄中にエラーが発生しました");
                }
                _cancellationTokenSource?.Dispose();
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
                await StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "StopAsync 中にエラーが発生しました");
            }
            _cancellationTokenSource?.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}
