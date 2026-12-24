using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// Owns leaderboard state: sorting, rank assignment and the one-refresh-at-a-time rule.
    /// Views observe StateChanged and render what is exposed here; they never sort or rank themselves.
    /// </summary>
    public sealed class LeaderboardPresenter
    {
        public sealed class RankedEntry
        {
            public RankedEntry(LeaderboardEntry entry, int rank)
            {
                Entry = entry;
                Rank = rank;
            }

            public LeaderboardEntry Entry { get; }
            public int Rank { get; }
        }

        private const string CancelledFirstLoadError = "Leaderboard load was cancelled. Refresh to try again.";

        private readonly ILeaderboardProvider provider;

        private LeaderboardState state = LeaderboardState.Loading;
        private List<RankedEntry> rows = new List<RankedEntry>();
        private string error = string.Empty;
        private bool refreshInFlight;

        public LeaderboardPresenter(ILeaderboardProvider provider)
        {
            this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        }

        /// <summary>Raised after every state change; views re-read the public properties.</summary>
        public event Action StateChanged;

        public LeaderboardState State => state;
        public IReadOnlyList<RankedEntry> Rows => rows;
        public string Error => error;

        /// <summary>Rows are only visible in Success; other states expose nothing so stale data cannot leak.</summary>
        public bool HasVisibleRows => state == LeaderboardState.Success && rows.Count > 0;

        /// <summary>Initial screen load: Loading, then whatever the provider returns (Success or Error).</summary>
        public async Task LoadInitialAsync(CancellationToken cancellationToken)
        {
            await LoadAsync(cancellationToken);
        }

        /// <summary>
        /// Manual refresh. Rejected while a load is already in flight, so repeated clicks
        /// never overlap operations. Returns false when rejected.
        /// </summary>
        public async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
        {
            if (refreshInFlight)
            {
                return false;
            }

            await LoadAsync(cancellationToken);
            return true;
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            refreshInFlight = true;

            // Kept so a cancelled load can put the board back as it was.
            LeaderboardState previousState = state;
            List<RankedEntry> previousRows = rows;
            string previousError = error;

            SetState(LeaderboardState.Loading, rows, string.Empty);
            try
            {
                LeaderboardResult result = await provider.LoadAsync(cancellationToken);

                // The provider may not honour the token; a result that arrives after the screen or
                // session ended is stale and must not be rendered.
                cancellationToken.ThrowIfCancellationRequested();

                // Reset before SetState so the render triggered by StateChanged never sees a
                // stale in-flight flag; the button locks on the Loading state, not on this.
                refreshInFlight = false;

                if (result.IsSuccess)
                {
                    SetState(result.Entries.Count > 0 ? LeaderboardState.Success : LeaderboardState.Empty, SortAndRank(result.Entries), string.Empty);
                }
                else
                {
                    SetState(LeaderboardState.Error, new List<RankedEntry>(), result.Error);
                }
            }
            catch (OperationCanceledException)
            {
                // Leaving the screen or signing out cancels the load. Show what was there before, or a
                // recoverable error if the very first load was cancelled, so the screen is never stuck.
                if (previousState == LeaderboardState.Loading)
                {
                    SetState(LeaderboardState.Error, new List<RankedEntry>(), CancelledFirstLoadError);
                }
                else
                {
                    SetState(previousState, previousRows, previousError);
                }

                throw;
            }
            finally
            {
                // Exception safety only; the normal path already reset above.
                refreshInFlight = false;
            }
        }

        private void SetState(LeaderboardState newState, List<RankedEntry> newRows, string newError)
        {
            state = newState;
            rows = newRows;
            error = newError;
            StateChanged?.Invoke();
        }

        private static List<RankedEntry> SortAndRank(IReadOnlyList<LeaderboardEntry> entries)
        {
            var sorted = new List<LeaderboardEntry>(entries);
            // Highest points first; ties broken by stable player id so the order is deterministic.
            sorted.Sort((a, b) =>
            {
                int byPoints = b.Points.CompareTo(a.Points);
                return byPoints != 0 ? byPoints : string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });

            var ranked = new List<RankedEntry>(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
            {
                ranked.Add(new RankedEntry(sorted[i], i + 1));
            }

            return ranked;
        }
    }
}
