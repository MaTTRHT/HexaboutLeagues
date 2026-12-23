using System.Text;
using Microsoft.AspNetCore.Connections;
using HexaboutLeagues.Stub;

var app = AppFactory.Build(args, port: 5080);
app.Run();

/// <summary>
/// Wires endpoints, request logging and failure injection (D21).
/// Static so tests can build the same app on a dynamic port.
/// </summary>
public static class AppFactory
{
    private const int BodyLogLimit = 600;
    private const int MaxInputs = 5_000;

    public static WebApplication Build(string[]? args, int port)
    {
        var builder = WebApplication.CreateBuilder(args ?? []);
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        builder.Logging.SetMinimumLevel(LogLevel.Warning); // keep default console logging for unhandled exceptions; requests are printed by the middleware below
        builder.Services.AddSingleton<FailureModes>();
        builder.Services.AddSingleton<LeagueStore>();

        var app = builder.Build();
        var modes = app.Services.GetRequiredService<FailureModes>();
        var store = app.Services.GetRequiredService<LeagueStore>();

        // ---- mode control (never failure-injected) ----
        app.MapGet("/_modes", () => Results.Json(modes.Snapshot()));
        app.MapPost("/_modes/{endpoint}/{mode}", (string endpoint, string mode, int? seconds) =>
        {
            if (!FailureModes.TryParseEndpoint(endpoint, out var e) ||
                !FailureModes.TryParseMode(mode, out var m))
            {
                return Results.Json(new Envelope("fail", null, "unknown endpoint or mode"), statusCode: 400);
            }
            modes.TrySet(e, m, seconds);
            Console.WriteLine($"[modes] {FailureModes.NameOf(e)} -> {FailureModes.NameOf(m)}" +
                              (m == FailureMode.Slow && seconds is > 0 ? $" ({seconds}s)" : ""));
            return Results.Json(modes.Snapshot());
        });

        // ---- request logging + failure injection (outermost) ----
        app.Use(async (ctx, next) =>
        {
            var kind = Classify(ctx.Request.Path);
            var player = ctx.Request.Headers["X-Player-Id"].FirstOrDefault() ?? "-";
            var appVersion = ctx.Request.Headers["X-App-Version"].FirstOrDefault() ?? "-";

            string body = "";
            if (HttpMethods.IsPost(ctx.Request.Method))
            {
                body = await ReadBodyAsync(ctx.Request);
            }

            var mode = kind is null ? "control" : modes.Describe(kind.Value);
            Console.WriteLine($"[req] {ctx.Request.Method} {ctx.Request.Path} player={player} app={appVersion} mode={mode}" +
                              (body.Length > 0 ? $" body={Truncate(body)}" : ""));

            if (kind is not null)
            {
                switch (modes.ModeOf(kind.Value))
                {
                    case FailureMode.Http500:
                        Console.WriteLine("[fail] injected HTTP 500");
                        await WriteEnvelope(ctx, StatusCodes.Status500InternalServerError, fail: true, message: "simulated internal error");
                        return;
                    case FailureMode.StatusFail:
                        Console.WriteLine("[fail] injected status=fail (HTTP 200)");
                        await WriteEnvelope(ctx, StatusCodes.Status200OK, fail: true, message: "simulated failure");
                        return;
                    case FailureMode.LostResponse when !HttpMethods.IsPost(ctx.Request.Method):
                        // Nothing to record for reads: send headers, then drop before any body.
                        Console.WriteLine("[lost-response] dropping connection before answer (read)");
                        await DropConnection(ctx);
                        return;
                    case FailureMode.Slow:
                        var secs = modes.SlowSeconds(kind.Value);
                        Console.WriteLine($"[slow] delaying {secs}s");
                        await Task.Delay(TimeSpan.FromSeconds(secs), ctx.RequestAborted);
                        break;
                }
            }

            try
            {
                await next();
            }
            catch (ConnectionAbortedException)
            {
                // connection dropped by us (lost-response) or the client
            }
            catch (OperationCanceledException)
            {
                // client went away (aborted request); nothing to do
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[error] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                throw;
            }
        });

        // ---- API endpoints ----
        app.MapGet("/v1/config", () =>
        {
            var data = new
            {
                leaguesEnabled = true,
                leagues = new
                {
                    weekResetUtcDay = 1,
                    lockHours = 3,
                    clientCutoffHours = 2.5,
                    singleClaimConfirmHours = 24,
                    retryFirstSeconds = 2,
                    retryCapSeconds = 300,
                },
            };
            return Results.Json(new Envelope("success", data, ""));
        });

        app.MapGet("/v1/leagues/me/leaderboard", (HttpContext ctx, LeagueStore store) =>
        {
            if (!TryGetPlayer(ctx, out var player, out var error))
            {
                return Results.Json(new Envelope("fail", null, error), statusCode: StatusCodes.Status401Unauthorized);
            }

            var payload = store.GetLeaderboard(player, DateTime.UtcNow);
            return Results.Json(new Envelope("success", payload, ""));
        });

        app.MapPost("/v1/matches/{matchId}/result", async (HttpContext ctx, string matchId, LeagueStore store, FailureModes modes) =>
        {
            if (!TryGetPlayer(ctx, out var player, out var error))
            {
                return Results.Json(new Envelope("fail", null, error), statusCode: StatusCodes.Status401Unauthorized);
            }

            var (outcome, startedAt, inputCount, parseError) = await ParseClaimAsync(ctx.Request);
            if (parseError is not null)
            {
                return Results.Json(new Envelope("fail", null, parseError), statusCode: StatusCodes.Status400BadRequest);
            }

            // Input histories are accepted and printed only; the stub does not store or compare them (see api-contract.md).
            if (inputCount > 0)
            {
                Console.WriteLine($"[inputs] player={player} match={matchId} moves={inputCount} -> accepted, not stored, not checked");
            }

            var result = store.Report(matchId, player, outcome, startedAt, DateTime.UtcNow);
            LogCounted(result);

            // lost-response: record first, then drop the connection before answering (D21).
            if (modes.ModeOf(StubEndpoint.Result) == FailureMode.LostResponse)
            {
                Console.WriteLine("[lost-response] recorded the result, dropping connection before answer");
                await DropConnection(ctx);
                return Results.Empty;
            }

            var data = new { state = Camel(result.State), pointsAwarded = result.PointsAwarded, leaguePoints = result.LeaguePoints };
            return Results.Json(new Envelope("success", data, ""));
        });

        Console.WriteLine("=== Hexabout Leagues stub (test double) ===");
        Console.WriteLine($"listening: http://127.0.0.1:{port}");
        Console.WriteLine($"seed: {store.LeagueCount} league(s), {store.MemberCount} players; unknown players join the first league with room");
        Console.WriteLine("modes: GET /_modes | POST /_modes/{config|leaderboard|result}/{normal|slow|http500|status-fail|lost-response}[?seconds=N]");
        Console.WriteLine($"rules: win={LeagueStore.WinPoints} pts (server-side only); late threshold {LeagueStore.LateThreshold.TotalHours:0.#}h; conflicting claims revert provisional points");
        Console.WriteLine("This stub uses fake identities and simulated verification; it proves client behavior, not production anti-cheat.");

        return app;
    }

    // ---- helpers ----

    private sealed record Envelope(string Status, object? Data, string Message);

    private static StubEndpoint? Classify(PathString path)
    {
        if (path.StartsWithSegments("/v1/config")) return StubEndpoint.Config;
        if (path.StartsWithSegments("/v1/leagues")) return StubEndpoint.Leaderboard;
        if (path.StartsWithSegments("/v1/matches")) return StubEndpoint.Result;
        return null;
    }

    private static bool TryGetPlayer(HttpContext ctx, out string player, out string error)
    {
        player = ctx.Request.Headers["X-Player-Id"].FirstOrDefault() ?? "";
        if (string.IsNullOrWhiteSpace(player))
        {
            error = "missing X-Player-Id header";
            return false;
        }
        error = "";
        return true;
    }

    private static async Task<string> ReadBodyAsync(HttpRequest request)
    {
        try
        {
            request.EnableBuffering();
            using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false,
                                                bufferSize: 1024, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            request.Body.Position = 0;
            return body;
        }
        catch
        {
            return "";
        }
    }

    private static async Task<(string outcome, DateTime? startedAt, int inputCount, string? error)> ParseClaimAsync(HttpRequest request)
    {
        string body;
        try
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, false, 1024, leaveOpen: true);
            body = await reader.ReadToEndAsync();
            request.Body.Position = 0;
        }
        catch
        {
            return ("", null, 0, "unreadable request body");
        }

        System.Text.Json.JsonDocument doc;
        try
        {
            doc = System.Text.Json.JsonDocument.Parse(body);
        }
        catch (System.Text.Json.JsonException)
        {
            return ("", null, 0, "invalid_request: body is not valid JSON");
        }

        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("claimedOutcome", out var outcomeEl) ||
                outcomeEl.ValueKind != System.Text.Json.JsonValueKind.String ||
                (outcomeEl.GetString() is not ("win" or "loss")))
            {
                return ("", null, 0, "invalid_request: claimedOutcome must be \"win\" or \"loss\"");
            }

            if (!doc.RootElement.TryGetProperty("startedAtUtc", out var startedEl) ||
                startedEl.ValueKind != System.Text.Json.JsonValueKind.String ||
                !DateTime.TryParse(startedEl.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                                   System.Globalization.DateTimeStyles.RoundtripKind,
                                   out var started) || started == default)
            {
                return ("", null, 0, "invalid_request: startedAtUtc must be an ISO-8601 UTC timestamp");
            }

            var inputCount = 0;
            if (doc.RootElement.TryGetProperty("inputs", out var inputsEl))
            {
                if (inputsEl.ValueKind != System.Text.Json.JsonValueKind.Array)
                {
                    return ("", null, 0, "invalid_request: inputs must be an array of moves");
                }

                foreach (var move in inputsEl.EnumerateArray())
                {
                    if (move.ValueKind != System.Text.Json.JsonValueKind.Object)
                    {
                        return ("", null, 0, "invalid_request: each entry in inputs must be an object");
                    }
                    inputCount++;
                }

                if (inputCount > MaxInputs)
                {
                    return ("", null, 0, $"invalid_request: inputs has more than {MaxInputs} moves");
                }

                if (!doc.RootElement.TryGetProperty("inputsHash", out var hashEl) ||
                    hashEl.ValueKind != System.Text.Json.JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(hashEl.GetString()))
                {
                    return ("", null, 0, "invalid_request: inputs requires a non-empty inputsHash");
                }
            }

            // Normalize to UTC for the late-threshold comparison ("Z" already parses as UTC via RoundtripKind).
            if (started.Kind == DateTimeKind.Local) started = started.ToUniversalTime();
            else if (started.Kind == DateTimeKind.Unspecified) started = DateTime.SpecifyKind(started, DateTimeKind.Utc);

            return (outcomeEl.GetString()!, started, inputCount, null);
        }
    }

    private static void LogCounted(ReportResult r) => Console.WriteLine(r.State switch
    {
        ReportState.Provisional when r.PointsAwarded > 0 =>
            $"[counted] player={r.PlayerId} match={r.MatchId} win -> +{r.PointsAwarded} provisional, weekly total={r.LeaguePoints}",
        ReportState.Provisional =>
            $"[counted] player={r.PlayerId} match={r.MatchId} -> provisional claim, +{r.PointsAwarded} pts, weekly total={r.LeaguePoints}",
        ReportState.Confirmed =>
            $"[counted] player={r.PlayerId} match={r.MatchId} -> claims agree, confirmed; +{r.PointsAwarded} pts, weekly total={r.LeaguePoints}",
        ReportState.AlreadyRecorded =>
            $"[counted] player={r.PlayerId} match={r.MatchId} duplicate -> no change (already recorded), weekly total={r.LeaguePoints}",
        ReportState.Conflict =>
            $"[counted] match={r.MatchId} conflict -> provisional points reverted, no points scored",
        ReportState.RejectedLate =>
            $"[counted] player={r.PlayerId} match={r.MatchId} -> rejected (late), no points",
        _ => $"[counted] player={r.PlayerId} match={r.MatchId} -> rejected, no points",
    });

    private static string Camel(ReportState state) => state switch
    {
        ReportState.Provisional => "provisional",
        ReportState.Confirmed => "confirmed",
        ReportState.AlreadyRecorded => "alreadyRecorded",
        ReportState.Conflict => "conflict",
        ReportState.RejectedLate => "rejected-late",
        _ => "rejected",
    };

    private static async Task WriteEnvelope(HttpContext ctx, int statusCode, bool fail, string message)
    {
        ctx.Response.StatusCode = statusCode;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new Envelope(fail ? "fail" : "success", null, message));
    }

    /// <summary>Sends response headers, then aborts the connection before any body is written.</summary>
    private static async Task DropConnection(HttpContext ctx)
    {
        ctx.Response.StatusCode = StatusCodes.Status200OK;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.StartAsync();
        ctx.Abort();
    }

    private static string Truncate(string s) =>
        s.Length <= BodyLogLimit ? s : s[..BodyLogLimit] + "…";
}
