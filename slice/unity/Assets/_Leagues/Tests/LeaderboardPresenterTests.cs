using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;
using NUnit.Framework;

namespace Hexabout.Leagues.Tests
{
    internal sealed class ScriptedLeaderboardProvider : ILeaderboardProvider
    {
        private readonly Queue<Func<CancellationToken, Task<LeaderboardResult>>> script = new Queue<Func<CancellationToken, Task<LeaderboardResult>>>();

        public int Calls { get; private set; }

        public void Enqueue(Func<CancellationToken, Task<LeaderboardResult>> next)
        {
            script.Enqueue(next);
        }

        public Task<LeaderboardResult> LoadAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return script.Dequeue()(cancellationToken);
        }

        public static LeaderboardResult TwoRows()
        {
            return LeaderboardResult.Success(new[]
            {
                new LeaderboardEntry("p-me", "me", 10, true),
                new LeaderboardEntry("p-other", "other", 20, false),
            });
        }
    }

    public class LeaderboardPresenterTests
    {
        [Test]
        public async Task InitialLoadIsLoadingThenSuccessRankedByPoints()
        {
            var provider = new ScriptedLeaderboardProvider();
            int loadingSeen = 0;
            var presenter = new LeaderboardPresenter(provider);
            presenter.StateChanged += () => loadingSeen += presenter.State == LeaderboardState.Loading ? 1 : 0;
            provider.Enqueue(_ => Task.FromResult(ScriptedLeaderboardProvider.TwoRows()));

            await presenter.LoadInitialAsync(CancellationToken.None);

            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Success));
            Assert.That(loadingSeen, Is.GreaterThan(0));
            Assert.That(presenter.Rows[0].Entry.PlayerId, Is.EqualTo("p-other"));
            Assert.That(presenter.Rows[0].Rank, Is.EqualTo(1));
            Assert.That(presenter.Rows[1].Rank, Is.EqualTo(2));
        }

        [Test]
        public async Task ProviderFailureIsAnErrorWithItsMessageAndNoRows()
        {
            var provider = new ScriptedLeaderboardProvider();
            provider.Enqueue(_ => Task.FromResult(LeaderboardResult.Failure("server busy")));
            var presenter = new LeaderboardPresenter(provider);

            await presenter.LoadInitialAsync(CancellationToken.None);

            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Error));
            Assert.That(presenter.Error, Is.EqualTo("server busy"));
            Assert.That(presenter.HasVisibleRows, Is.False);
        }

        [Test]
        public async Task CancelledRefreshRestoresTheBoardThatWasShowing()
        {
            var provider = new ScriptedLeaderboardProvider();
            provider.Enqueue(_ => Task.FromResult(ScriptedLeaderboardProvider.TwoRows()));
            var presenter = new LeaderboardPresenter(provider);
            await presenter.LoadInitialAsync(CancellationToken.None);

            var token = new CancellationTokenSource();
            provider.Enqueue(_ => { token.Cancel(); return Task.FromCanceled<LeaderboardResult>(token.Token); });

            Assert.ThrowsAsync<OperationCanceledException>(async () => await presenter.TryRefreshAsync(token.Token));

            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Success));
            Assert.That(presenter.Rows.Count, Is.EqualTo(2));
            Assert.That(presenter.HasVisibleRows, Is.True);
        }

        [Test]
        public async Task CancelledFirstLoadLeavesARecoverableErrorNotStuckLoading()
        {
            var provider = new ScriptedLeaderboardProvider();
            var token = new CancellationTokenSource();
            provider.Enqueue(_ => { token.Cancel(); return Task.FromCanceled<LeaderboardResult>(token.Token); });
            var presenter = new LeaderboardPresenter(provider);

            Assert.ThrowsAsync<OperationCanceledException>(async () => await presenter.LoadInitialAsync(token.Token));

            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Error));
            Assert.That(presenter.HasVisibleRows, Is.False);

            // The board is not stuck: a later refresh works.
            provider.Enqueue(_ => Task.FromResult(ScriptedLeaderboardProvider.TwoRows()));
            Assert.That(await presenter.TryRefreshAsync(CancellationToken.None), Is.True);
            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Success));
        }

        [Test]
        public async Task LateResultFromAProviderThatIgnoresTheTokenIsNotRendered()
        {
            var pending = new TaskCompletionSource<LeaderboardResult>();
            var provider = new ScriptedLeaderboardProvider();
            provider.Enqueue(_ => pending.Task);
            var presenter = new LeaderboardPresenter(provider);
            var token = new CancellationTokenSource();

            Task load = presenter.LoadInitialAsync(token.Token);
            token.Cancel();
            pending.SetResult(ScriptedLeaderboardProvider.TwoRows());

            Assert.That(() => load, Throws.InstanceOf<OperationCanceledException>());
            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Error));
            Assert.That(presenter.HasVisibleRows, Is.False, "a response that outlived the screen must not be rendered");
        }

        [Test]
        public async Task RefreshDuringALoadIsRejectedAndDoesNotCallTheProvider()
        {
            var pending = new TaskCompletionSource<LeaderboardResult>();
            var provider = new ScriptedLeaderboardProvider();
            provider.Enqueue(_ => pending.Task);
            var presenter = new LeaderboardPresenter(provider);

            Task load = presenter.LoadInitialAsync(CancellationToken.None);
            bool accepted = await presenter.TryRefreshAsync(CancellationToken.None);

            Assert.That(accepted, Is.False);
            Assert.That(provider.Calls, Is.EqualTo(1));

            pending.SetResult(ScriptedLeaderboardProvider.TwoRows());
            await load;
        }

        [Test]
        public async Task EmptyBoardShowsEmptyWithNoRows()
        {
            var provider = new ScriptedLeaderboardProvider();
            provider.Enqueue(_ => Task.FromResult(LeaderboardResult.Success(new List<LeaderboardEntry>())));
            var presenter = new LeaderboardPresenter(provider);

            await presenter.LoadInitialAsync(CancellationToken.None);

            Assert.That(presenter.State, Is.EqualTo(LeaderboardState.Empty));
            Assert.That(presenter.HasVisibleRows, Is.False);
        }
    }
}
