using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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
    /// <returns>入力されたビルダー（ Fluent ）</returns>
    public static IEndpointRouteBuilder MapSimulatorApi(this IEndpointRouteBuilder app, SimulatorManager manager)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(manager);

        var group = app.MapGroup("/api").WithTags("Simulators");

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
            try
            {
                manager.ApplyScenarioTo(body.SimulatorId, body.Path);
                return Results.Ok(new { simulatorId = body.SimulatorId, path = body.Path });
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

        return app;
    }
}
