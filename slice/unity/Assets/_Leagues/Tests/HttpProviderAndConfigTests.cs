using System;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Infrastructure;
using NUnit.Framework;

namespace Hexabout.Leagues.Tests
{
    /// <summary>Stands in for the HTTP client: returns scripted data, throws scripted failures, or ignores the token.</summary>
    internal sealed class FakeLeagueApi : ILeagueApi
    {
        public Func<CancellationToken, Task<JsonValue>> OnGet { get; set; }

        public Task<JsonValue> GetAsync(string path, CancellationToken cancellationToken)
        {
            return OnGet(cancellationToken);
        }

        public Task<LeagueApiResponse> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
        {
            throw new System.InvalidOperationException("These tests do not POST.");
        }

        public static FakeLeagueApi Returning(string dataJson)
        {
            JsonValue data = JsonParser.Parse(dataJson);
            return new FakeLeagueApi { OnGet = _ => Task.FromResult(data) };
        }

        public static FakeLeagueApi Failing(LeagueApiErrorKind kind)
        {
            return new FakeLeagueApi { OnGet = _ => throw new LeagueApiException(kind, "api failure") };
        }
    }

    internal sealed class FakeFlagCache : ILeagueFlagCache
    {
        public bool? Stored { get; private set; }
        public bool? Seeded { get; set; }

        public bool TryGetEnabled(out bool enabled)
        {
            enabled = Stored ?? Seeded ?? false;
            return Stored.HasValue || Seeded.HasValue;
        }

        public void Store(bool enabled)
        {
            Stored = enabled;
        }
    }

    public class HttpLeaderboardProviderTests
    {
        private const string Board = "{\"leagueId\":\"L-1a2b\",\"myRow\":{\"playerId\":\"p-me\",\"points\":10,\"rank\":1},\"rows\":[{\"playerId\":\"p-me\",\"name\":\"you\",\"points\":10,\"rank\":1}]}";

        [Test]
        public async Task MapsSuccessToEntries()
        {
            var session = LeagueSession.SignedIn("p-me");
            var provider = new HttpLeaderboardProvider(FakeLeagueApi.Returning(Board), session);

            LeaderboardResult result = await provider.LoadAsync(CancellationToken.None);

            Assert.That(result.IsSuccess, Is.True, result.Error);
            Assert.That(result.Entries.Count, Is.EqualTo(1));
            Assert.That(result.Entries[0].IsCurrentPlayer, Is.True);
        }

        [Test]
        public async Task ShowsTheApiMessageForEveryFailureKind()
        {
            foreach (LeagueApiErrorKind kind in Enum.GetValues(typeof(LeagueApiErrorKind)))
            {
                var session = LeagueSession.SignedIn("p-me");
                var provider = new HttpLeaderboardProvider(FakeLeagueApi.Failing(kind), session);

                // HTTP 200 with status=fail arrives here as EnvelopeFail and must not read as success.
                LeaderboardResult result = await provider.LoadAsync(CancellationToken.None);

                Assert.That(result.IsSuccess, Is.False, kind.ToString());
                Assert.That(result.Error, Is.EqualTo("api failure"), kind.ToString());
            }
        }

        [Test]
        public async Task DataThatBreaksTheContractIsAFailure()
        {
            var session = LeagueSession.SignedIn("p-me");
            var provider = new HttpLeaderboardProvider(FakeLeagueApi.Returning("{\"leagueId\":\"L\",\"rows\":\"nope\"}"), session);

            LeaderboardResult result = await provider.LoadAsync(CancellationToken.None);

            Assert.That(result.IsSuccess, Is.False);
        }

        [Test]
        public async Task AlreadyCancelledTokenSendsNothing()
        {
            int calls = 0;
            var api = new FakeLeagueApi { OnGet = _ => { calls++; return Task.FromResult(JsonParser.Parse("null")); } };
            var provider = new HttpLeaderboardProvider(api, LeagueSession.SignedIn("p-me"));

            Assert.ThrowsAsync<OperationCanceledException>(async () => await provider.LoadAsync(new CancellationToken(canceled: true)));
            Assert.That(calls, Is.EqualTo(0));
        }

        [Test]
        public async Task ResponseArrivingAfterTheScreenTokenIsCancelledIsDiscarded()
        {
            // The fake ignores the token on purpose: it answers only after the screen has gone.
            var pending = new TaskCompletionSource<JsonValue>();
            var api = new FakeLeagueApi { OnGet = _ => pending.Task };
            var provider = new HttpLeaderboardProvider(api, LeagueSession.SignedIn("p-me"));
            var screenToken = new CancellationTokenSource();

            Task<LeaderboardResult> load = provider.LoadAsync(screenToken.Token);
            screenToken.Cancel();
            pending.SetResult(JsonParser.Parse(Board));

            Assert.That(load.IsCanceled, Is.True);
        }

        [Test]
        public async Task ResponseArrivingAfterSignOutIsDiscarded()
        {
            var pending = new TaskCompletionSource<JsonValue>();
            var api = new FakeLeagueApi { OnGet = _ => pending.Task };
            var session = LeagueSession.SignedIn("p-me");
            var provider = new HttpLeaderboardProvider(api, session);

            Task<LeaderboardResult> load = provider.LoadAsync(CancellationToken.None);
            session.SignOut();
            pending.SetResult(JsonParser.Parse(Board));

            Assert.That(load.IsCanceled, Is.True);
            Assert.That(session.PlayerId, Is.Null);
        }

        [Test]
        public async Task ResponseFromBeforeASignInIsNotAppliedToTheNewIdentity()
        {
            var pending = new TaskCompletionSource<JsonValue>();
            var api = new FakeLeagueApi { OnGet = _ => pending.Task };
            var session = LeagueSession.SignedIn("p-me");
            var provider = new HttpLeaderboardProvider(api, session);

            Task<LeaderboardResult> load = provider.LoadAsync(CancellationToken.None);
            session.SignIn("p-other");
            pending.SetResult(JsonParser.Parse(Board));

            Assert.That(load.IsCanceled, Is.True);
            Assert.That(session.PlayerId, Is.EqualTo("p-other"));
        }

        [Test]
        public void SignedOutSessionHasNoIdentity()
        {
            var session = LeagueSession.SignedIn("p-me");

            session.SignOut();

            Assert.That(session.PlayerId, Is.Null);
            Assert.That(session.CancellationToken.IsCancellationRequested, Is.False, "the new token belongs to the signed-out state");
        }

        [Test]
        public void SignInRequiresAnIdentity()
        {
            Assert.That(() => LeagueSession.SignedIn("  "), Throws.InstanceOf<ArgumentException>());
        }
    }

    public class HttpLeagueConfigSourceTests
    {
        private const string EnabledConfig = "{\"leaguesEnabled\":true,\"leagues\":{\"retryCapSeconds\":300}}";

        [Test]
        public async Task EnabledFlagIsStoredAndReported()
        {
            var cache = new FakeFlagCache();
            var source = new HttpLeagueConfigSource(FakeLeagueApi.Returning(EnabledConfig), LeagueSession.SignedIn("p-me"), cache);

            LeagueFlagOutcome outcome = await source.GetLeaguesEnabledAsync(CancellationToken.None);

            Assert.That(outcome, Is.EqualTo(LeagueFlagOutcome.Enabled));
            Assert.That(cache.Stored, Is.True);
        }

        [Test]
        public async Task DisabledFlagIsStoredAndReported()
        {
            var cache = new FakeFlagCache { Seeded = true };
            var source = new HttpLeagueConfigSource(FakeLeagueApi.Returning("{\"leaguesEnabled\":false}"), LeagueSession.SignedIn("p-me"), cache);

            LeagueFlagOutcome outcome = await source.GetLeaguesEnabledAsync(CancellationToken.None);

            Assert.That(outcome, Is.EqualTo(LeagueFlagOutcome.Disabled));
            Assert.That(cache.Stored, Is.False);
        }

        [TestCase(true, LeagueFlagOutcome.Enabled)]
        [TestCase(false, LeagueFlagOutcome.Disabled)]
        public async Task FailedFetchFallsBackToTheLastCachedValue(bool cached, LeagueFlagOutcome expected)
        {
            foreach (LeagueApiErrorKind kind in new[] { LeagueApiErrorKind.Network, LeagueApiErrorKind.TimedOut, LeagueApiErrorKind.ServerError, LeagueApiErrorKind.EnvelopeFail, LeagueApiErrorKind.MalformedResponse, LeagueApiErrorKind.Unauthorized })
            {
                var cache = new FakeFlagCache { Seeded = cached };
                var source = new HttpLeagueConfigSource(FakeLeagueApi.Failing(kind), LeagueSession.SignedIn("p-me"), cache);

                LeagueFlagOutcome outcome = await source.GetLeaguesEnabledAsync(CancellationToken.None);

                Assert.That(outcome, Is.EqualTo(expected), kind.ToString());
                Assert.That(cache.Stored, Is.Null, "a failed fetch must not overwrite the cache: " + kind);
            }
        }

        [Test]
        public async Task FailedFetchWithNoCacheIsUnavailable()
        {
            var source = new HttpLeagueConfigSource(FakeLeagueApi.Failing(LeagueApiErrorKind.Network), LeagueSession.SignedIn("p-me"), new FakeFlagCache());

            LeagueFlagOutcome outcome = await source.GetLeaguesEnabledAsync(CancellationToken.None);

            Assert.That(outcome, Is.EqualTo(LeagueFlagOutcome.Unavailable));
        }

        [TestCase("{\"leagues\":{}}")]
        [TestCase("{\"leaguesEnabled\":\"true\"}")]
        [TestCase("{\"leaguesEnabled\":1}")]
        [TestCase("{\"leaguesEnabled\":null}")]
        [TestCase("[]")]
        [TestCase("null")]
        public async Task MissingOrNonBooleanFlagIsNeverReadAsOff(string json)
        {
            var cache = new FakeFlagCache { Seeded = true };
            var source = new HttpLeagueConfigSource(FakeLeagueApi.Returning(json), LeagueSession.SignedIn("p-me"), cache);

            Assert.That(await source.GetLeaguesEnabledAsync(CancellationToken.None), Is.EqualTo(LeagueFlagOutcome.Enabled));
            Assert.That(cache.Stored, Is.Null);

            var cold = new HttpLeagueConfigSource(FakeLeagueApi.Returning(json), LeagueSession.SignedIn("p-me"), new FakeFlagCache());

            Assert.That(await cold.GetLeaguesEnabledAsync(CancellationToken.None), Is.EqualTo(LeagueFlagOutcome.Unavailable));
        }

        [Test]
        public async Task CancellationIsNotSwallowed()
        {
            var pending = new TaskCompletionSource<JsonValue>();
            var api = new FakeLeagueApi { OnGet = _ => pending.Task };
            var source = new HttpLeagueConfigSource(api, LeagueSession.SignedIn("p-me"), new FakeFlagCache { Seeded = true });
            var token = new CancellationTokenSource();

            Task<LeagueFlagOutcome> fetch = source.GetLeaguesEnabledAsync(token.Token);
            token.Cancel();
            pending.SetResult(JsonParser.Parse(EnabledConfig));

            Assert.That(fetch.IsCanceled, Is.True);
        }
    }
}
