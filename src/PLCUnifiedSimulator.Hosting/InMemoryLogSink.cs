using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>リングバッファが保持するログエントリ 1 件 (#33)。</summary>
/// <param name="Id">単調増加の連番。クライアント側の増分取得に使用する</param>
/// <param name="Timestamp">発生時刻 (UTC)</param>
/// <param name="Level">.NET のログレベル名（Trace / Debug / Information / Warning / Error / Critical）</param>
/// <param name="Source">ログを出力したカテゴリ（例: <c>Simulator.mitsubishi</c>）</param>
/// <param name="Message">整形済みのメッセージ</param>
/// <param name="Exception">例外があればその文字列</param>
public sealed record LogEntryDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")] long Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("timestamp")] DateTime Timestamp,
    [property: System.Text.Json.Serialization.JsonPropertyName("level")] string Level,
    [property: System.Text.Json.Serialization.JsonPropertyName("source")] string Source,
    [property: System.Text.Json.Serialization.JsonPropertyName("message")] string Message,
    [property: System.Text.Json.Serialization.JsonPropertyName("exception")] string? Exception);

/// <summary>
/// メモリ内リングバッファのログシンク (#33)。
/// GUI のログ一覧と SignalR 配信の両方がここから読み出す。
/// </summary>
public sealed class InMemoryLogSink
{
    private readonly ConcurrentQueue<LogEntryDto> _entries = new();
    private readonly object _sync = new();
    private long _sequence;
    private int _capacity;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="capacity">保持する最大件数。超過分は古い順に破棄</param>
    public InMemoryLogSink(int capacity = 5000)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "容量は 1 以上を指定してください");
        }

        _capacity = capacity;
    }

    /// <summary>新しいエントリが追加されたときに発火する (#33)。SignalR 配信に使用する。</summary>
    public event Action<LogEntryDto>? EntryWritten;

    /// <summary>現在の保持件数。</summary>
    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>保持中の最大件数を取得・設定する (#33。設定時に古い分を詰め直す)。</summary>
    public int Capacity
    {
        get => Volatile.Read(ref _capacity);
        set
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "容量は 1 以上を指定してください");
            }

            lock (_sync)
            {
                _capacity = value;
                Trim();
            }
        }
    }

    /// <summary>
    /// エントリを追加する。
    /// </summary>
    /// <param name="level">ログレベル</param>
    /// <param name="category">ログカテゴリ</param>
    /// <param name="message">整形済みメッセージ</param>
    /// <param name="exception">関連する例外（省略可）</param>
    /// <returns>追加されたエントリ</returns>
    public LogEntryDto Add(LogLevel level, string category, string message, Exception? exception)
    {
        var entry = new LogEntryDto(
            Interlocked.Increment(ref _sequence),
            DateTime.UtcNow,
            level.ToString(),
            category,
            message,
            exception?.ToString());

        lock (_sync)
        {
            _entries.Enqueue(entry);
            Trim();
        }

        EntryWritten?.Invoke(entry);
        return entry;
    }

    /// <summary>
    /// 保持中のエントリを絞り込んで返す。
    /// </summary>
    /// <param name="minLevel">このレベル以上のみ（省略可）</param>
    /// <param name="sourceContains">カテゴリの部分一致（省略可）</param>
    /// <param name="textContains">メッセージの部分一致（省略可）</param>
    /// <param name="afterId">この ID より後のエントリのみ（増分取得用・省略可）</param>
    /// <param name="take">最大取得件数。新しい順に絞り込み、結果は古い順に並べて返す（既定 500）</param>
    public IReadOnlyList<LogEntryDto> Query(
        LogLevel? minLevel = null,
        string? sourceContains = null,
        string? textContains = null,
        long? afterId = null,
        int take = 500)
    {
        LogEntryDto[] snapshot;
        lock (_sync)
        {
            snapshot = _entries.ToArray();
        }

        IEnumerable<LogEntryDto> q = snapshot;

        if (minLevel.HasValue)
        {
            var rank = LevelRank(minLevel.Value.ToString());
            q = q.Where(e => LevelRank(e.Level) >= rank);
        }

        if (!string.IsNullOrWhiteSpace(sourceContains))
        {
            q = q.Where(e => e.Source.Contains(sourceContains, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(textContains))
        {
            q = q.Where(e => e.Message.Contains(textContains, StringComparison.OrdinalIgnoreCase));
        }

        if (afterId.HasValue)
        {
            q = q.Where(e => e.Id > afterId.Value);
        }

        var result = q.ToList();
        var limit = take <= 0 ? 500 : take;

        // 直近のログが見えるように、末尾（新しい側）を古い順のまま返す。
        return result.Count <= limit ? result : result[^limit..];
    }

    /// <summary>全エントリを破棄する。</summary>
    public void Clear()
    {
        lock (_sync)
        {
            _entries.Clear();
        }
    }

    private void Trim()
    {
        while (_entries.Count > _capacity && _entries.TryDequeue(out _))
        {
            // 古いエントリを破棄
        }
    }

    private static int LevelRank(string level) => level switch
    {
        "Trace" => 0,
        "Debug" => 1,
        "Information" => 2,
        "Warning" => 3,
        "Error" => 4,
        "Critical" => 5,
        _ => 2,
    };
}

/// <summary>
/// <see cref="InMemoryLogSink"/> へログを書き込む <see cref="ILoggerProvider"/> (#33)。
/// </summary>
public sealed class RingBufferLoggerProvider : ILoggerProvider
{
    private readonly InMemoryLogSink _sink;
    private readonly LogLevel _minimumLevel;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="sink">書き込み先シンク</param>
    /// <param name="minimumLevel">シンクへ保持する最低レベル</param>
    public RingBufferLoggerProvider(InMemoryLogSink sink, LogLevel minimumLevel = LogLevel.Information)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _minimumLevel = minimumLevel;
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new RingBufferLogger(_sink, categoryName, _minimumLevel);

    /// <inheritdoc />
    public void Dispose()
    {
        // シンクは呼び出し側が所有するため破棄しない。
    }

    private sealed class RingBufferLogger : ILogger
    {
        private readonly InMemoryLogSink _sink;
        private readonly string _category;
        private readonly LogLevel _minimumLevel;

        internal RingBufferLogger(InMemoryLogSink sink, string category, LogLevel minimumLevel)
        {
            _sink = sink;
            _category = category;
            _minimumLevel = minimumLevel;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None && logLevel >= _minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(formatter);

            var message = formatter(state, exception);
            if (string.IsNullOrEmpty(message) && exception is null)
            {
                return;
            }

            _sink.Add(logLevel, _category, message, exception);
        }
    }
}
