using System.Threading;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Mock;
using Hexabout.Leagues.Presentation;
using UnityEngine;

namespace Hexabout.Leagues.Composition
{
    /// <summary>
    /// Manual wiring (no DI container): builds the presenter over the mock provider and binds
    /// it to the screen. This is the only place that knows both Mock and Presentation.
    /// When the real API client arrives, only this class changes.
    /// </summary>
    [DisallowMultipleComponent]
    public class LeaguesBootstrapper : MonoBehaviour
    {
        [SerializeField] private LeaderboardScreen screen;
        [SerializeField] private int mockDelayMilliseconds = 1500;

        private async void Start()
        {
            IDelayer delayer = new TaskDelayDelayer();
            var provider = new MockLeaderboardProvider(delayer, mockDelayMilliseconds);
            var presenter = new LeaderboardPresenter(provider);
            var reporter = new MockMatchReporter();

            screen.Bind(presenter, reporter);

            try
            {
                await presenter.LoadInitialAsync(CancellationToken.None);
            }
            catch (System.OperationCanceledException)
            {
                // Shutting down; nothing to render.
            }
        }
    }
}
