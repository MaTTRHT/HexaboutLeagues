using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;
using UnityEngine;

namespace Hexabout.Leagues.Mock
{
    /// <summary>
    /// Local stand-in for the future API client. Holds the only copy of the mock dataset and
    /// a deterministic outcome cycle so UI states can be tested without a backend:
    /// first call (initial load) succeeds; each later load walks Error → Success → Empty, repeating.
    /// </summary>
    public sealed class MockLeaderboardProvider : ILeaderboardProvider
    {
        private readonly IDelayer delayer;
        private readonly int delayMilliseconds;
        private int loadCount;

        public MockLeaderboardProvider(IDelayer delayer, int delayMilliseconds)
        {
            this.delayer = delayer;
            this.delayMilliseconds = delayMilliseconds;
        }

        public async Task<LeaderboardResult> LoadAsync(CancellationToken cancellationToken)
        {
            await delayer.WaitAsync(delayMilliseconds, cancellationToken);

            bool isInitialLoad = loadCount++ == 0;
            if (isInitialLoad)
            {
                return LeaderboardResult.Success(Dataset);
            }

            // (loadCount - 2) walks 0,1,2,... through the post-initial cycle.
            return ((loadCount - 2) % 3) switch
            {
                0 => LeaderboardResult.Failure("Mock error: leaderboard request failed."),
                1 => LeaderboardResult.Success(Dataset),
                _ => LeaderboardResult.Success(new LeaderboardEntry[0])
            };
        }

        /// <summary>
        /// The single copy of the mock dataset: 10 fictional players, stable ids,
        /// exactly one current player. Deliberately unsorted; ranking is the presenter's job.
        /// </summary>
        private static readonly LeaderboardEntry[] Dataset =
        {
            new LeaderboardEntry("p-01", "NovaByte", 1480, false),
            new LeaderboardEntry("p-02", "QuartzFox", 1240, false),
            new LeaderboardEntry("p-03", "Pixel Nomad", 995, false),
            new LeaderboardEntry("p-04", "SkyChip", 872, false),
            new LeaderboardEntry("p-05", "TurboMantis", 760, false),
            new LeaderboardEntry("p-06", "EchoLark", 645, false),
            new LeaderboardEntry("p-07", "HexHunter", 590, true),
            new LeaderboardEntry("p-08", "DriftKoi", 430, false),
            new LeaderboardEntry("p-09", "MossRunner", 318, false),
            new LeaderboardEntry("p-10", "StaticPanda", 205, false)
        };
    }
}
