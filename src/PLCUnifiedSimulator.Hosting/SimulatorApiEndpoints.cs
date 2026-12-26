using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>
/// シミュレータ制御用 REST API（ASP.NET Core Minimal API）のエンドポイントをマッピングする (#29)。
/// </summary>
public static class SimulatorApiEndpoints
{
    /// <summary>
    /// <paramref name="app"/> に <c>/api</c> 配下のシミュレータ制御エンドポイントを登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="manager">管理対象のシミュレータマネージャ</param>
    /// <param name="logSink">ログリングバッファ。指定すると <c>/api/logs</c> を追加 (#33)</param>
    /// <param name="settings">設定ストア。指定すると <c>/api/settings</c> を追加 (#33)</param>
    /// <param name="pathRoot">
    /// スナップショット / シナリオで許可する基準ディレクトリ (#33)。
    /// 指定すると、クライアントが渡したパスはこの配下に限定される（ディレクトリ外は 403）。
    /// null の場合は制限しないため、HTTP サーバーでは必ず指定すること。
    /// </param>
    /// <returns>入力されたビルダー（ Fluent ）</returns>
    public static IEndpointRouteBuilder MapSimulatorApi(
        this IEndpointRouteBuilder app,
        SimulatorManager manager,
        InMemoryLogSink? logSink = null,
        AppSettingsStore? settings = null,
        string? pathRoot = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(manager);

        var group = app.MapGroup("/api").WithTags("Simulators");

        MapCatalog(group);
        MapRuntimeStats(group, manager);

        // GET /api/simulators — 起動中のシミュレータ一覧
        group.MapGet("/simulators", () => Results.Ok(manager.List()));

        // POST /api/simulators — シミュレータ起動
        group.MapPost("/simulators", async (SimulatorConfig config, CancellationToken cancellationToken) =>
        {
            try
            {
                var info = await manager.StartAsync(config, cancellationToken);
                return Results.Created($"/api/simulators/{info.Id}", info);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // DELETE /api/simulators/{id} — 停止
        group.MapDelete("/simulators/{id}", async (string id) =>
        {
            var stopped = await manager.StopAsync(id);
            return stopped
                ? Results.NoContent()
                : Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" });
        });

        // GET /api/devices/{id}/{type}/{address} — 値読み取り
        group.MapGet("/devices/{id}/{type}/{address:int}", (string id, string type, int address, int size = 1) =>
        {
            var snapshot = manager.Read(id, type, address, size);
            return snapshot is null
                ? Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" })
                : Results.Ok(snapshot);
        });

        // PUT /api/devices/{id}/{type}/{address} — 値設定
        group.MapPut("/devices/{id}/{type}/{address:int}", (string id, string type, int address, DeviceWriteRequest body, int size = 1) =>
        {
            var bytes = body.ToBytes();
            if (bytes is null)
            {
                return Results.BadRequest(new { error = "word / bit / bytes のいずれかを指定してください。" });
            }

            if (!manager.Write(id, type, address, bytes, size))
            {
                return Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" });
            }

            return Results.Ok(manager.Read(id, type, address, size));
        });

        // GET /api/scenarios — 適用中シナリオ一覧
        group.MapGet("/scenarios", () => Results.Ok(manager.ListScenarios()));

        // POST /api/scenarios — シナリオ読込・適用
        group.MapPost("/scenarios", (ScenarioApplyRequest body) =>
        {
            string path;
            try
            {
                path = ResolveAllowedPath(body.Path, pathRoot);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            try
            {
                manager.ApplyScenarioTo(body.SimulatorId, path);
                return Results.Ok(new { simulatorId = body.SimulatorId, path });
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // POST /api/simulators/{id}/snapshot — 全デバイス値をファイルへ保存 (#33)
        group.MapPost("/simulators/{id}/snapshot", async (string id, SnapshotRequest body, CancellationToken cancellationToken) =>
        {
            string path;
            try
            {
                path = ResolveAllowedPath(body.Path, pathRoot);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            try
            {
                var saved = await manager.SnapshotAsync(id, path, cancellationToken).ConfigureAwait(false);
                return saved is null
                    ? Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" })
                    : Results.Ok(new { simulatorId = id, path = saved });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        if (logSink is not null)
        {
            MapLogs(group, logSink);
        }

        if (settings is not null)
        {
            MapSettings(group, settings);
        }

        return app;
    }

    /// <summary>
    /// クライアント指定のファイルパスを <paramref name="pathRoot"/> 配下に限定する (#33)。
    /// HTTP 経由の任意ファイル書き込み / 読み取りを防ぐための境界。
    /// </summary>
    /// <param name="raw">クライアントが指定したパス（相対または絶対）</param>
    /// <param name="pathRoot">許可する基準ディレクトリ。null の場合は無制限</param>
    /// <returns>正規化された絶対パス（<paramref name="pathRoot"/> が null の場合は入力のまま）</returns>
    /// <exception cref="ArgumentException">パスが空の場合</exception>
    /// <exception cref="UnauthorizedAccessException">基準ディレクトリの外を指す場合</exception>
    private static string ResolveAllowedPath(string raw, string? pathRoot)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("パスを指定してください。", nameof(raw));
        }

        if (pathRoot is null)
        {
            return raw;
        }

        var root = Path.GetFullPath(pathRoot);
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.IsPathRooted(raw) ? raw : Path.Combine(root, raw));

        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                $"許可されたディレクトリの外のパスは指定できません。基準: {root}");
        }

        return full;
    }

    /// <summary>プロトコル / シリーズ / デバイスのカタログエンドポイント (#33)。</summary>
    private static void MapCatalog(RouteGroupBuilder group)
    {
        // GET /api/catalog/protocols — プロトコルモジュール一覧
        group.MapGet("/catalog/protocols", () => Results.Ok(DeviceCatalog.Protocols()));

        // GET /api/catalog/series?protocol=... — 指定プロトコルのシリーズ一覧
        group.MapGet("/catalog/series", (string protocol = "mitsubishi") =>
        {
            try
            {
                return Results.Ok(DeviceCatalog.Series(protocol));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // GET /api/catalog/devices?protocol=...&series=... — 対応デバイス一覧
        group.MapGet("/catalog/devices", (string protocol = "mitsubishi", string? series = null) =>
        {
            try
            {
                return Results.Ok(DeviceCatalog.Devices(protocol, series));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });
    }

    /// <summary>稼働統計エンドポイント (#33)。</summary>
    private static void MapRuntimeStats(RouteGroupBuilder group, SimulatorManager manager)
    {
        // GET /api/stats — システム全体の稼働統計
        group.MapGet("/stats", () => Results.Ok(manager.Stats()));
    }

    /// <summary>ログ一覧エンドポイント (#33)。</summary>
    private static void MapLogs(RouteGroupBuilder group, InMemoryLogSink sink)
    {
        // GET /api/logs — 保持中ログの絞り込み取得
        group.MapGet("/logs", (string? level, string? source, string? text, long? after, int? take) =>
        {
            LogLevel? minLevel = null;
            if (!string.IsNullOrWhiteSpace(level))
            {
                if (!Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) || parsed == LogLevel.None)
                {
                    return Results.BadRequest(new
                    {
                        error = $"未対応のログレベルです: {level}",
                    });
                }

                minLevel = parsed;
            }

            return Results.Ok(sink.Query(minLevel, source, text, after, take ?? 500));
        });

        // GET /api/logs/count — 保持件数と容量
        group.MapGet("/logs/count", () => Results.Ok(new { count = sink.Count, capacity = sink.Capacity }));

        // DELETE /api/logs — バッファを空にし、削除件数を返す
        group.MapDelete("/logs", () =>
        {
            var cleared = sink.Count;
            sink.Clear();
            return Results.Ok(new { cleared });
        });
    }

    /// <summary>設定エンドポイント (#33)。</summary>
    private static void MapSettings(RouteGroupBuilder group, AppSettingsStore store)
    {
        // GET /api/settings — 現在の設定
        group.MapGet("/settings", () => Results.Ok(store.Get()));

        // PUT /api/settings — 設定を置換
        group.MapPut("/settings", (UiSettings body) =>
        {
            try
            {
                return Results.Ok(store.Set(body));
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // POST /api/settings/reset — 既定値へ戻す
        group.MapPost("/settings/reset", () => Results.Ok(store.Reset()));
    }
}
