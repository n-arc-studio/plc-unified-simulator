using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace PLCUnifiedSimulator.Hosting;

/// <summary>CLI プロキシの実行要求 (#33)。</summary>
public sealed class CliRunRequest
{
    /// <summary>実行するコマンド（read / write / list-devices / status）。</summary>
    [System.Text.Json.Serialization.JsonPropertyName("command")]
    public string Command { get; set; } = string.Empty;

    /// <summary>コマンドに渡す引数配列（例: <c>["--protocol","mitsubishi","--address","D100"]</c>）。</summary>
    [System.Text.Json.Serialization.JsonPropertyName("args")]
    public List<string> Args { get; set; } = new();
}

/// <summary>CLI プロキシの実行結果 (#33)。</summary>
/// <param name="ExitCode">コンソールと同じ終了コード（0=成功 / 1=失敗 / 2=引数エラー）</param>
public sealed record CliRunResult(
    [property: System.Text.Json.Serialization.JsonPropertyName("command")] string Command,
    [property: System.Text.Json.Serialization.JsonPropertyName("exitCode")] int ExitCode,
    [property: System.Text.Json.Serialization.JsonPropertyName("stdout")] string Stdout,
    [property: System.Text.Json.Serialization.JsonPropertyName("stderr")] string Stderr,
    [property: System.Text.Json.Serialization.JsonPropertyName("elapsedMs")] long ElapsedMs);

/// <summary>
/// コンソールクライアントコマンドをプロセスを起動せずに実行する REST プロキシ (#33)。
/// 実装本体（<c>CliClient</c>）は Console プロジェクト側にあるため、
/// 実行関数を注入する形にして Hosting → Console の循環参照を避けている。
/// </summary>
public static class CliApiEndpoints
{
    /// <summary>GUI から許可するコマンド。</summary>
    public static readonly IReadOnlyList<string> AllowedCommands =
        ["read", "write", "list-devices", "status"];

    /// <summary>
    /// <c>POST /api/cli</c> を登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="runner">
    /// (コマンド, 引数, 標準出力, 標準エラー, キャンセルトークン) → 終了コード を実行する関数。
    /// 実装側が出力をこのライタへ書き出す。
    /// </param>
    public static IEndpointRouteBuilder MapCliApi(
        this IEndpointRouteBuilder app,
        Func<string, IReadOnlyList<string>, TextWriter, TextWriter, CancellationToken, Task<int>> runner)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(runner);

        var group = app.MapGroup("/api").WithTags("Cli");

        // GET /api/cli/commands — GUI のコマンドピッカー用
        group.MapGet("/cli/commands", () => Results.Ok(AllowedCommands));

        // POST /api/cli — コマンド実行（stdout / stderr / exitCode を返す）
        group.MapPost("/cli", async (CliRunRequest request, CancellationToken cancellationToken) =>
        {
            var command = request.Command.Trim().ToLowerInvariant();

            if (!AllowedCommands.Contains(command, StringComparer.Ordinal))
            {
                return Results.BadRequest(new CliRunResult(
                    request.Command,
                    2,
                    string.Empty,
                    $"未対応のコマンドです: {request.Command}（許可: {string.Join(", ", AllowedCommands)}）",
                    0));
            }

            var stdout = new StringWriter();
            var stderr = new StringWriter();
            var startedAt = Environment.TickCount64;
            int exitCode;

            try
            {
                exitCode = await runner(command, request.Args, stdout, stderr, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Results.Ok(new CliRunResult(
                    command, 1, stdout.ToString(), "実行がキャンセルされました。", Environment.TickCount64 - startedAt));
            }
            catch (Exception ex)
            {
                return Results.Ok(new CliRunResult(
                    command, 2, stdout.ToString(), ex.Message, Environment.TickCount64 - startedAt));
            }

            return Results.Ok(new CliRunResult(
                command,
                exitCode,
                stdout.ToString(),
                stderr.ToString(),
                Environment.TickCount64 - startedAt));
        });

        return app;
    }
}
