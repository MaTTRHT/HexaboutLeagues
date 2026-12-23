using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using HexaboutLeagues.Stub;
using Xunit;

namespace HexaboutLeagues.Stub.Tests;

/// <summary>
/// End-to-end tests against the real stub app on a dynamic port (docs/engineering/testing.md §4).
/// Each test gets a fresh app/store, so failure-mode changes stay isolated.
/// </summary>
public sealed class StubTests : IDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _client;

    public StubTests()
    {
        _app = AppFactory.Build(args: null, port: 0);
        _app.StartAsync().GetAwaiter().GetResult();
        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public void Dispose()
    {
        _client.Dispose();
        _app.StopAsync().GetAwaiter().GetResult();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    // ---- helpers ----

    private HttpRequestMessage Request(HttpMethod method, string path, string? playerId = "p-test", string? jsonBody = null)
    {
        var msg = new HttpRequestMessage(method, path);
        if (playerId is not null) msg.Headers.Add("X-Player-Id", playerId);
        msg.Headers.Add("X-App-Version", "1.4.2");
        if (jsonBody is not null)
        {
            msg.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }
        return msg;
    }

    private Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg) =>
        _client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead);

    private async Task<(HttpStatusCode status, JsonElement root)> EnvelopeAsync(HttpRequestMessage msg)
    {
        using var response = await SendAsync(msg);
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return (response.StatusCode, doc.RootElement.Clone());
    }

    private Task<(HttpStatusCode status, JsonElement root)> GetLeaderboardAsync(string playerId = "p-test") =>
        EnvelopeAsync(Request(HttpMethod.Get, "/v1/leagues/me/leaderboard", playerId));

    private Task<(HttpStatusCode status, JsonElement root)> PostResultAsync(
        string matchId, string outcome, string? playerId = "p-test", DateTime? startedAtUtc = null) =>
        EnvelopeAsync(Request(HttpMethod.Post, $"/v1/matches/{matchId}/result", playerId,
            jsonBody: $$"""
            {"claimedOutcome":"{{outcome}}","startedAtUtc":"{{(startedAtUtc ?? DateTime.UtcNow.AddHours(-1)).ToString("O")}}"}
            """));

    private async Task SetModeAsync(string endpoint, string mode) =>
        await SendAsync(Request(HttpMethod.Post, $"/_modes/{endpoint}/{mode}", playerId: null));

    private async Task<JsonElement> MyLeaderboardRowAsync(string playerId = "p-test")
    {
        var (_, root) = await GetLeaderboardAsync(playerId);
        Assert.Equal("success", root.GetProperty("status").GetString());
        return root.GetProperty("data").GetProperty("myRow").Clone();
    }

    private static string StateOf(JsonElement resultEnvelope) =>
        resultEnvelope.GetProperty("data").GetProperty("state").GetString()!;

    // ---- tests (docs/engineering/testing.md §4) ----

    [Fact]
    public async Task DuplicateReport_IsCountedOnce()
    {
        var (first, firstBody) = await PostResultAsync("m-1", "win");
        Assert.Equal(HttpStatusCode.OK, first);
        Assert.Equal("provisional", StateOf(firstBody));
        Assert.Equal(3, firstBody.GetProperty("data").GetProperty("pointsAwarded").GetInt32());
        Assert.Equal(3, firstBody.GetProperty("data").GetProperty("leaguePoints").GetInt32());

        var (second, secondBody) = await PostResultAsync("m-1", "win");
        Assert.Equal(HttpStatusCode.OK, second);
        Assert.Equal("alreadyRecorded", StateOf(secondBody));
        Assert.Equal(0, secondBody.GetProperty("data").GetProperty("pointsAwarded").GetInt32());
        Assert.Equal(3, secondBody.GetProperty("data").GetProperty("leaguePoints").GetInt32());

        var myRow = await MyLeaderboardRowAsync();
        Assert.Equal(3, myRow.GetProperty("points").GetInt32());
    }

    [Fact]
    public async Task LostResponse_RecordsResult_ThenRepeatIsAlreadyRecorded()
    {
        // First a normal win so the player has a baseline of 3 points.
        await PostResultAsync("m-1", "win");

        // Set lost-response mode: the stub records the result, then drops the connection.
        await SetModeAsync("result", "lost-response");
        await Assert.ThrowsAnyAsync<Exception>(() => SendAsync(Request(
            HttpMethod.Post, "/v1/matches/m-2/result", jsonBody:
            $$"""{"claimedOutcome":"win","startedAtUtc":"{{DateTime.UtcNow.AddHours(-1):O}}"}""")));

        // The result WAS counted despite the lost answer.
        var myRow = await MyLeaderboardRowAsync();
        Assert.Equal(6, myRow.GetProperty("points").GetInt32());

        // Back to normal mode: a retry of the same report must not count again.
        await SetModeAsync("result", "normal");
        var (status, body) = await PostResultAsync("m-2", "win");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("alreadyRecorded", StateOf(body));

        var myRowAfter = await MyLeaderboardRowAsync();
        Assert.Equal(6, myRowAfter.GetProperty("points").GetInt32());
    }

    [Fact]
    public async Task StatusFailMode_ReturnsHttp200WithFailEnvelope()
    {
        await SetModeAsync("leaderboard", "status-fail");
        var (status, root) = await GetLeaderboardAsync();
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("fail", root.GetProperty("status").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Http500Mode_Returns500()
    {
        await SetModeAsync("config", "http500");
        var (status, root) = await EnvelopeAsync(Request(HttpMethod.Get, "/v1/config"));
        Assert.Equal(HttpStatusCode.InternalServerError, status);
        Assert.Equal("fail", root.GetProperty("status").GetString());
    }

    [Fact]
    public async Task SeededLeaderboard_Has50Rows_Ranked1ToN()
    {
        var (_, root) = await GetLeaderboardAsync();
        var data = root.GetProperty("data");
        var rows = data.GetProperty("rows");
        Assert.Equal(50, rows.GetArrayLength());

        var previousPoints = int.MaxValue;
        for (var i = 0; i < rows.GetArrayLength(); i++)
        {
            var row = rows[i];
            Assert.Equal(i + 1, row.GetProperty("rank").GetInt32());
            var points = row.GetProperty("points").GetInt32();
            Assert.True(points <= previousPoints, "rows must be ordered by points descending");
            previousPoints = points;
        }

        Assert.False(data.GetProperty("myRow").GetProperty("provisional").GetBoolean(),
            "a fresh player has no unconfirmed claims");
    }

    [Fact]
    public async Task Config_ReturnsLeaguesFlag()
    {
        var (status, root) = await EnvelopeAsync(Request(HttpMethod.Get, "/v1/config"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("success", root.GetProperty("status").GetString());
        Assert.True(root.GetProperty("data").GetProperty("leaguesEnabled").GetBoolean());
    }

    [Fact]
    public async Task ConflictingClaims_AreNeverScored_AndRevertProvisionalPoints()
    {
        // Player A claims a win -> +3 provisional.
        var (_, aBody) = await PostResultAsync("m-c", "win", playerId: "p-a");
        Assert.Equal("provisional", StateOf(aBody));
        Assert.Equal(3, (await MyLeaderboardRowAsync("p-a")).GetProperty("points").GetInt32());

        // Player B claims a win for the same match -> conflict, never scored.
        var (_, bBody) = await PostResultAsync("m-c", "win", playerId: "p-b");
        Assert.Equal("conflict", StateOf(bBody));

        // A's provisional points are reverted.
        var aRow = await MyLeaderboardRowAsync("p-a");
        Assert.Equal(0, aRow.GetProperty("points").GetInt32());
        Assert.False(aRow.GetProperty("provisional").GetBoolean());
    }

    [Fact]
    public async Task LateReport_IsRejectedPermanently()
    {
        var (_, body) = await PostResultAsync("m-late", "win", startedAtUtc: DateTime.UtcNow.AddHours(-7));
        Assert.Equal("rejected-late", StateOf(body));

        var myRow = await MyLeaderboardRowAsync();
        Assert.Equal(0, myRow.GetProperty("points").GetInt32());
    }

    [Fact]
    public async Task AgreeingPair_ConfirmsTheWin()
    {
        var (_, aBody) = await PostResultAsync("m-pair", "win", playerId: "p-a");
        Assert.Equal("provisional", StateOf(aBody));

        var (_, bBody) = await PostResultAsync("m-pair", "loss", playerId: "p-b");
        Assert.Equal("confirmed", StateOf(bBody));

        var aRow = await MyLeaderboardRowAsync("p-a");
        Assert.Equal(3, aRow.GetProperty("points").GetInt32());
        Assert.False(aRow.GetProperty("provisional").GetBoolean());
    }

    [Fact]
    public async Task MissingPlayerHeader_IsUnauthorized()
    {
        var (status, root) = await GetLeaderboardAsync(playerId: null);
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal("fail", root.GetProperty("status").GetString());
    }

    [Fact]
    public async Task InvalidOutcome_IsBadRequest()
    {
        var (status, root) = await PostResultAsync("m-bad", "superwin");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("fail", root.GetProperty("status").GetString());
    }

    private const string WithInputs =
        """{"claimedOutcome":"win","startedAtUtc":"%START%","inputs":[{"t":1203,"p":"a","a":"swap:3,4"}],"inputsHash":"sha256:abc"}""";

    [Fact]
    public async Task InputHistory_IsAccepted_NotChecked()
    {
        var (status, root) = await EnvelopeAsync(Request(HttpMethod.Post, "/v1/matches/m-in/result", "p-test",
            jsonBody: WithInputs.Replace("%START%", DateTime.UtcNow.AddHours(-1).ToString("O"))));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("provisional", StateOf(root));

        // A claim without inputs is still valid, and no comparison happens on the second claim.
        var (other, otherRoot) = await PostResultAsync("m-in", "win", playerId: "p-other");
        Assert.Equal(HttpStatusCode.OK, other);
        Assert.Equal("conflict", StateOf(otherRoot));
    }

    [Theory]
    [InlineData("""{"claimedOutcome":"win","startedAtUtc":"%START%","inputs":[{"t":1}]}""")]
    [InlineData("""{"claimedOutcome":"win","startedAtUtc":"%START%","inputs":"none","inputsHash":"x"}""")]
    [InlineData("""{"claimedOutcome":"win","startedAtUtc":"%START%","inputs":["swap"],"inputsHash":"x"}""")]
    public async Task MalformedInputHistory_IsBadRequest(string body)
    {
        var (status, root) = await EnvelopeAsync(Request(HttpMethod.Post, "/v1/matches/m-bad-in/result", "p-test",
            jsonBody: body.Replace("%START%", DateTime.UtcNow.AddHours(-1).ToString("O"))));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("fail", root.GetProperty("status").GetString());
        Assert.StartsWith("invalid_request", root.GetProperty("message").GetString());
    }
}
