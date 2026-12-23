using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// Source of leaderboard data. Implemented today by the mock provider and later by the
    /// API client in Infrastructure; the presenter depends on this port only.
    /// </summary>
    public interface ILeaderboardProvider
    {
        Task<LeaderboardResult> LoadAsync(CancellationToken cancellationToken);
    }

    /// <summary>Typed outcome of a leaderboard load; never a bare list, so failure is not representable as success.</summary>
    public sealed class LeaderboardResult
    {
        public static LeaderboardResult Success(IReadOnlyList<LeaderboardEntry> entries)
        {
            return new LeaderboardResult(entries, null);
        }

        public static LeaderboardResult Failure(string message)
        {
            return new LeaderboardResult(null, message);
        }

        private LeaderboardResult(IReadOnlyList<LeaderboardEntry> entries, string error)
        {
            Entries = entries;
            Error = error;
        }

        /// <summary>Populated on success; null on failure.</summary>
        public IReadOnlyList<LeaderboardEntry> Entries { get; }

        /// <summary>Failure description; null on success.</summary>
        public string Error { get; }

        public bool IsSuccess => Entries != null;
    }
}
