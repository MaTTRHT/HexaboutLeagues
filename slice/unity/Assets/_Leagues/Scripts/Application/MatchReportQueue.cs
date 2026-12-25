using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Application
{
    public enum MatchReportSettlementKind
    {
        Recorded,
        AlreadyRecorded,
        PermanentlyRefused,
    }

    /// <summary>A report left the queue. Raised once per report.</summary>
    public sealed class MatchReportSettlement
    {
        public MatchReportSettlement(MatchReportEntry entry, MatchReportSettlementKind kind, int totalPoints, string reason)
        {
            Entry = entry;
            Kind = kind;
            TotalPoints = totalPoints;
            Reason = reason;
        }

        public MatchReportEntry Entry { get; }
        public MatchReportSettlementKind Kind { get; }
        public int TotalPoints { get; }
        public string Reason { get; }
    }

    public enum MatchPumpOutcome
    {
        NothingDue,
        Settled,
        RetryScheduled,
        Paused,
    }

    public sealed class MatchPumpResult
    {
        public MatchPumpResult(MatchPumpOutcome outcome, MatchReportEntry entry, MatchSendResult result, DateTime? nextDueUtc)
        {
            Outcome = outcome;
            Entry = entry;
            SendResult = result;
            NextDueUtc = nextDueUtc;
        }

        public static MatchPumpResult NothingDue(DateTime? nextDueUtc) => new MatchPumpResult(MatchPumpOutcome.NothingDue, null, null, nextDueUtc);

        public MatchPumpOutcome Outcome { get; }

        /// <summary>The entry this pump handled; null when nothing was due.</summary>
        public MatchReportEntry Entry { get; }

        /// <summary>How the server answered; null for NothingDue and Paused.</summary>
        public MatchSendResult SendResult { get; }

        /// <summary>When the earliest waiting entry becomes due; null when nothing is waiting.</summary>
        public DateTime? NextDueUtc { get; }
    }

    /// <summary>
    /// Durable match-report queue (D18/D19/D20). Entries are saved before the first send; one send
    /// at a time; only the signed-in player's entries are sent; a retry reuses the stored report,
    /// match and body. All members must be called on the main thread.
    /// </summary>
    public sealed class MatchReportQueue
    {
        public const int FirstRetrySeconds = 2;
        public const int RetryCapSeconds = 300;
        public const double JitterMin = 0.5;
        public const double JitterMax = 1.0;

        private readonly IReportQueueStore store;
        private readonly IMatchResultApi api;
        private readonly LeagueSession session;
        private readonly IClock clock;
        private readonly IDelayer delayer;
        private readonly IRandomSource random;
        private readonly Action<string> log;

        // Retry schedule of this run, by report id. Not persisted: after a restart every pending
        // entry is sent once before backoff resumes (rule 8), so no entry needs a stored due time.
        private readonly Dictionary<string, DateTime> dueAtUtc = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private TaskCompletionSource<bool> wake;

        public MatchReportQueue(IReportQueueStore store, IMatchResultApi api, LeagueSession session, IClock clock, IDelayer delayer, IRandomSource random, Action<string> log)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.delayer = delayer ?? throw new ArgumentNullException(nameof(delayer));
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            this.log = log ?? (message => { });
        }

        /// <summary>Raised when a report leaves the queue: counted, already counted, or refused for good.</summary>
        public event Action<MatchReportSettlement> Settled;

        /// <summary>True after a 401. Nothing is sent while paused; entries are kept.</summary>
        public bool IsPaused { get; private set; }

        /// <summary>The identity reports are sent as; null while signed out.</summary>
        public string SignedInPlayerId => session.PlayerId;

        /// <summary>
        /// Adds a report and saves it before any send. The owner is stamped from the signed-in
        /// identity, never trusted from the caller. One entry per (matchId, owner): a repeat
        /// returns the stored entry and adds nothing.
        /// </summary>
        public MatchReportEntry Enqueue(MatchReportEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            if (string.IsNullOrEmpty(session.PlayerId))
            {
                throw new InvalidOperationException("No player is signed in; the report is not queued.");
            }

            if (!string.IsNullOrEmpty(entry.OwnerPlayerId) && !entry.IsOwnedBy(session.PlayerId))
            {
                throw new ArgumentException("A report cannot be queued for another player.", nameof(entry));
            }

            entry.OwnerPlayerId = session.PlayerId;
            if (!entry.IsValid())
            {
                throw new ArgumentException("The report is incomplete.", nameof(entry));
            }

            MatchReportEntry stored = null;
            Commit(entries =>
            {
                stored = entries.Find(other => MatchReportEntry.IsSameClaim(other, entry)) ?? entry;
                if (ReferenceEquals(stored, entry))
                {
                    entries.Add(entry);
                }
            });

            if (ReferenceEquals(stored, entry))
            {
                wake?.TrySetResult(true);
            }

            return stored;
        }

        /// <summary>
        /// Sends at most one due entry and records the outcome in the store. Returns NothingDue
        /// when no entry of the signed-in player is due. Throws only when cancelled; a cancelled
        /// send leaves its entry exactly as it was.
        /// </summary>
        public async Task<MatchPumpResult> PumpAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string owner = session.PlayerId;
            if (IsPaused || string.IsNullOrEmpty(owner))
            {
                return MatchPumpResult.NothingDue(null);
            }

            DateTime now = clock.UtcNow;
            MatchReportEntry due = null;
            DateTime dueReadyAt = DateTime.MinValue;
            DateTime? nextDue = null;

            foreach (MatchReportEntry entry in store.Load())
            {
                if (!entry.IsOwnedBy(owner))
                {
                    continue;
                }

                // An entry not tried in this run is sent at once, whether new or reloaded after a restart.
                DateTime readyAt = dueAtUtc.TryGetValue(entry.ReportId, out DateTime scheduled) ? scheduled : DateTime.MinValue;

                // A waiting entry never blocks another: only entries whose time has come are candidates.
                if (readyAt > now)
                {
                    if (nextDue == null || readyAt < nextDue)
                    {
                        nextDue = readyAt;
                    }

                    continue;
                }

                if (due == null || IsEarlier(readyAt, entry, dueReadyAt, due))
                {
                    due = entry;
                    dueReadyAt = readyAt;
                }
            }

            return due == null ? MatchPumpResult.NothingDue(nextDue) : await SendAsync(due, cancellationToken);
        }

        /// <summary>The single send loop. Ends when <paramref name="cancellationToken"/> fires.</summary>
        public async Task RunAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    MatchPumpResult result = await PumpAsync(cancellationToken);
                    if (result.Outcome != MatchPumpOutcome.NothingDue)
                    {
                        continue;
                    }

                    // Nothing to send now: wait for the next due time, or for a new report.
                    int milliseconds = Timeout.Infinite;
                    if (!IsPaused && session.PlayerId != null && result.NextDueUtc.HasValue)
                    {
                        double remaining = (result.NextDueUtc.Value - clock.UtcNow).TotalMilliseconds;
                        milliseconds = (int)Math.Max(1d, Math.Min(int.MaxValue / 2d, remaining));
                    }

                    wake = new TaskCompletionSource<bool>();
                    Task delay = delayer.WaitAsync(milliseconds, cancellationToken);
                    await Task.WhenAny(wake.Task, delay);
                }
            }
            catch (OperationCanceledException)
            {
                // Shutting down or signed out; pending entries stay on disk.
            }
        }

        private async Task<MatchPumpResult> SendAsync(MatchReportEntry entry, CancellationToken cancellationToken)
        {
            // The app token and the session token are separate: a sign-out cancels this send.
            int sessionVersion = session.Version;
            MatchSendResult result;
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, session.CancellationToken))
            {
                // If this throws (cancelled or signed out) no attempt is counted and the entry stays as saved.
                result = await api.SendAsync(entry, linked.Token);
            }

            // A late answer from a session that has since ended changes nothing.
            if (!session.IsCurrent(sessionVersion) || cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("The session ended while the report was being sent.");
            }

            switch (result.Disposition)
            {
                case MatchSendDisposition.Accepted:
                case MatchSendDisposition.AlreadyRecorded:
                    Remove(entry.ReportId);
                    Settled?.Invoke(new MatchReportSettlement(
                        entry,
                        result.Disposition == MatchSendDisposition.Accepted ? MatchReportSettlementKind.Recorded : MatchReportSettlementKind.AlreadyRecorded,
                        result.TotalPoints,
                        null));
                    return new MatchPumpResult(MatchPumpOutcome.Settled, entry, result, null);

                case MatchSendDisposition.Permanent:
                    Remove(entry.ReportId);
                    log("Match report " + entry.ReportId + " (match " + entry.MatchId + ", player " + entry.OwnerPlayerId + ") was refused for good: " + result.Reason + ". Removed from the queue.");
                    Settled?.Invoke(new MatchReportSettlement(entry, MatchReportSettlementKind.PermanentlyRefused, 0, result.Reason));
                    return new MatchPumpResult(MatchPumpOutcome.Settled, entry, result, null);

                case MatchSendDisposition.Unauthorized:
                    IsPaused = true;
                    log("Match reports paused: not authorized (" + result.Reason + "). Reports are kept.");
                    return new MatchPumpResult(MatchPumpOutcome.Paused, entry, result, null);

                default:
                    DateTime? dueAt = ScheduleRetry(entry, result);
                    return new MatchPumpResult(MatchPumpOutcome.RetryScheduled, entry, result, dueAt);
            }
        }

        /// <summary>attempts++, wait = min(2 × 2^(attempts-1), 300) s, then a random 50–100 % of it; never earlier than Retry-After.</summary>
        private DateTime? ScheduleRetry(MatchReportEntry entry, MatchSendResult result)
        {
            int attempts = entry.Attempts + 1;
            double waitSeconds = BackoffSeconds(attempts);
            double jitter = JitterMin + random.NextDouble() * (JitterMax - JitterMin);
            double effectiveSeconds = waitSeconds * jitter;
            if (result.RetryAfterSeconds.HasValue)
            {
                effectiveSeconds = Math.Max(effectiveSeconds, result.RetryAfterSeconds.Value);
            }

            bool stored = false;
            Commit(entries =>
            {
                int index = entries.FindIndex(other => string.Equals(other.ReportId, entry.ReportId, StringComparison.Ordinal));
                if (index >= 0)
                {
                    MatchReportEntry current = entries[index];
                    current.Attempts = attempts;
                    current.RetryWaitTime = waitSeconds;
                    stored = true;
                }
            });

            if (!stored)
            {
                dueAtUtc.Remove(entry.ReportId);
                return null;
            }

            DateTime dueAt = clock.UtcNow.AddSeconds(effectiveSeconds);
            dueAtUtc[entry.ReportId] = dueAt;
            return dueAt;
        }

        /// <summary>2, 4, 8, … seconds, capped at 300.</summary>
        public static double BackoffSeconds(int attempts)
        {
            if (attempts <= 0)
            {
                return 0d;
            }

            return Math.Min(FirstRetrySeconds * Math.Pow(2d, attempts - 1), RetryCapSeconds);
        }

        private static bool IsEarlier(DateTime readyAt, MatchReportEntry candidate, DateTime currentReadyAt, MatchReportEntry current)
        {
            if (readyAt != currentReadyAt)
            {
                return readyAt < currentReadyAt;
            }

            int byFinished = string.CompareOrdinal(candidate.FinishedAtUtc, current.FinishedAtUtc);
            return byFinished != 0 ? byFinished < 0 : string.CompareOrdinal(candidate.ReportId, current.ReportId) < 0;
        }

        private void Remove(string reportId)
        {
            dueAtUtc.Remove(reportId);
            Commit(entries => entries.RemoveAll(other => string.Equals(other.ReportId, reportId, StringComparison.Ordinal)));
        }

        /// <summary>Reloads, mutates and saves in one step so nothing enqueued meanwhile is lost.</summary>
        private void Commit(Action<List<MatchReportEntry>> mutate)
        {
            var entries = new List<MatchReportEntry>(store.Load());
            mutate(entries);

            // Oldest first on disk, so "drop oldest" at the size cap is the first entries.
            entries.Sort(CompareEntries);
            store.Save(entries);
        }

        private static int CompareEntries(MatchReportEntry a, MatchReportEntry b)
        {
            int byFinished = string.CompareOrdinal(a.FinishedAtUtc, b.FinishedAtUtc);
            return byFinished != 0 ? byFinished : string.CompareOrdinal(a.ReportId, b.ReportId);
        }
    }
}
