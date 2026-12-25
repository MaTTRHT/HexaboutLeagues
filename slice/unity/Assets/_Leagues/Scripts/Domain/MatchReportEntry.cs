using System;

namespace Hexabout.Leagues.Domain
{
    /// <summary>Claimed outcomes. The client only ever claims one of these; points are never sent.</summary>
    public static class MatchOutcome
    {
        public const string Win = "win";
        public const string Loss = "loss";

        public static bool IsValid(string outcome)
        {
            return outcome == Win || outcome == Loss;
        }
    }

    /// <summary>
    /// One pending match report (D18). The identity that must survive retries is the pair
    /// (matchId, ownerPlayerId); reportId is the stable client-side id of the report itself.
    /// The server deduplicates on (matchId, playerId) and never trusts anything here for points.
    /// </summary>
    public sealed class MatchReportEntry
    {
        public string ReportId { get; set; }
        public string OwnerPlayerId { get; set; }
        public string MatchId { get; set; }
        public string OpponentId { get; set; }
        public string Outcome { get; set; }
        public string FinishedAtUtc { get; set; }
        public int Attempts { get; set; }
        public double RetryWaitTime { get; set; }

        public static MatchReportEntry CreateNew(string reportId, string ownerPlayerId, string matchId, string opponentId, string outcome, string finishedAtUtc)
        {
            var entry = new MatchReportEntry
            {
                ReportId = reportId,
                OwnerPlayerId = ownerPlayerId,
                MatchId = matchId,
                OpponentId = opponentId,
                Outcome = outcome,
                FinishedAtUtc = finishedAtUtc,
            };

            if (!entry.IsValid())
            {
                throw new ArgumentException("A report needs ids, an owner, a win/loss outcome and a finish time.", nameof(outcome));
            }

            return entry;
        }

        /// <summary>Stable identity of one claim: the same match reported by the same player.</summary>
        public static bool IsSameClaim(MatchReportEntry a, MatchReportEntry b)
        {
            return string.Equals(a.MatchId, b.MatchId, StringComparison.Ordinal)
                && string.Equals(a.OwnerPlayerId, b.OwnerPlayerId, StringComparison.Ordinal);
        }

        public bool IsOwnedBy(string playerId)
        {
            return !string.IsNullOrEmpty(playerId) && string.Equals(OwnerPlayerId, playerId, StringComparison.Ordinal);
        }

        public bool IsValid()
        {
            return !string.IsNullOrEmpty(ReportId)
                && !string.IsNullOrEmpty(OwnerPlayerId)
                && !string.IsNullOrEmpty(MatchId)
                && !string.IsNullOrEmpty(OpponentId)
                && MatchOutcome.IsValid(Outcome)
                && !string.IsNullOrEmpty(FinishedAtUtc)
                && Attempts >= 0
                && RetryWaitTime >= 0d;
        }
    }
}
