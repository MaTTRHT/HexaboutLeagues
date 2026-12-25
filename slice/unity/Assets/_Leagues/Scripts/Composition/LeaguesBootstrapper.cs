using System;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Infrastructure;
using Hexabout.Leagues.Presentation;
using UnityEngine;

namespace Hexabout.Leagues.Composition
{
    /// <summary>
    /// Manual wiring (no DI container): builds the presenter over the API client and binds it to
    /// the screen. This is the only place that knows both Infrastructure and Presentation.
    /// </summary>
    [DisallowMultipleComponent]
    public class LeaguesBootstrapper : MonoBehaviour
    {
        [SerializeField] private LeaderboardScreen screen;
        [SerializeField] private string baseUrl = "http://127.0.0.1:5080";

        [Tooltip("Development identity only (X-Player-Id); there is no sign-in flow in this slice.")]
        [SerializeField] private string playerId = "p-dev";

        [Tooltip("Sent as X-App-Version on every request. Empty = the player build version (Application.version).")]
        [SerializeField] private string appVersion = string.Empty;

        private CancellationTokenSource queueCts;

        // [SerializeField] private int mockDelayMilliseconds = 1500; // this was used for mock data (commented)
        private async void Start()
        {
            string version = string.IsNullOrEmpty(appVersion) ? UnityEngine.Application.version : appVersion;
            var session = LeagueSession.SignedIn(playerId);
            var api = new HttpLeagueApi(baseUrl, version, session);
            var config = new HttpLeagueConfigSource(api, session, new PlayerPrefsLeagueFlagCache(version));

            ILeaderboardProvider provider = new LeagueFlagGate(
                config,
                new HttpLeaderboardProvider(api, session),
                HideScreen);

            // Match reports: durable queue on disk, one send loop for the signed-in player.
            var store = new JsonFileReportQueueStore(
                System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "leagues", "reports.json"),
                log: message => Debug.Log(message));
            var delayer = new TaskDelayDelayer();
            var reportApi = new HttpMatchResultApi(api, session);
            var queue = new MatchReportQueue(store, reportApi, session, new SystemClock(), delayer, new SystemRandomSource(), message => Debug.Log(message));

            var presenter = new LeaderboardPresenter(provider);

            screen.Bind(presenter, queue);

            // The send loop lives as long as this object, not as the screen: leaving the screen
            // must not stop the queue (conventions §4); only sign-out does. A loop that faults
            // anyway is logged, so it can never die silently.
            queueCts = new CancellationTokenSource();
            Task loop = queue.RunAsync(queueCts.Token);
            _ = loop.ContinueWith(
                t => Debug.LogError("Match report loop stopped unexpectedly: " + t.Exception?.GetBaseException().Message),
                TaskContinuationOptions.OnlyOnFaulted);

            try
            {
                // The screen's own token: disabling the screen aborts the request (conventions §4).
                await presenter.LoadInitialAsync(screen.LifetimeToken);
            }
            catch (OperationCanceledException)
            {
                // Screen disabled while loading; the presenter has restored a safe state.
            }
        }

        private void OnDestroy()
        {
            queueCts?.Cancel();
            queueCts?.Dispose();
            queueCts = null;
        }

        private void HideScreen()
        {
            // Flag off hides the feature (D16).
            screen.gameObject.SetActive(false);
        }

        /// <summary>
        /// Reads the flag before every load (D16): off hides the screen; unavailable, with no cached
        /// value, is a recoverable error; on defers to the real provider.
        /// </summary>
        private sealed class LeagueFlagGate : ILeaderboardProvider
        {
            private readonly ILeagueConfigSource config;
            private readonly ILeaderboardProvider inner;
            private readonly Action onDisabled;

            public LeagueFlagGate(ILeagueConfigSource config, ILeaderboardProvider inner, Action onDisabled)
            {
                this.config = config;
                this.inner = inner;
                this.onDisabled = onDisabled;
            }

            public async Task<LeaderboardResult> LoadAsync(CancellationToken cancellationToken)
            {
                LeagueFlagOutcome flag = await config.GetLeaguesEnabledAsync(cancellationToken);
                switch (flag)
                {
                    case LeagueFlagOutcome.Disabled:
                        onDisabled();
                        return LeaderboardResult.Failure("Leagues are not available.");
                    case LeagueFlagOutcome.Unavailable:
                        return LeaderboardResult.Failure("Leagues are unavailable right now. Refresh to try again.");
                    default:
                        return await inner.LoadAsync(cancellationToken);
                }
            }
        }
    }
}
