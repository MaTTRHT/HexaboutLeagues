using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Application
{
    /// <summary>Durable queue storage (D18). One list for all owners; entries carry their owner.</summary>
    public interface IReportQueueStore
    {
        IReadOnlyList<MatchReportEntry> Load();

        void Save(IReadOnlyList<MatchReportEntry> entries);
    }

    public interface IClock
    {
        DateTime UtcNow { get; }
    }

    /// <summary>Uniform double in [0, 1). Injected so jitter is reproducible in tests.</summary>
    public interface IRandomSource
    {
        double NextDouble();
    }

    public enum MatchSendDisposition
    {
        /// <summary>The server accepted the claim. Remove the entry.</summary>
        Accepted,

        /// <summary>The server already has this exact claim. Success; remove the entry, nothing recounted.</summary>
        AlreadyRecorded,

        /// <summary>Temporary failure. Keep the entry and retry with backoff.</summary>
        Retry,

        /// <summary>The server refuses this claim for good. Remove the entry and log; never retry.</summary>
        Permanent,

        /// <summary>HTTP 401. Pause; keep the entry and add no attempt.</summary>
        Unauthorized,
    }

    /// <summary>What one send attempt resulted in. There is no "failure" that is not classified.</summary>
    public sealed class MatchSendResult
    {
        private MatchSendResult(MatchSendDisposition disposition, string state, int totalPoints, string reason, double? retryAfterSeconds)
        {
            Disposition = disposition;
            State = state;
            TotalPoints = totalPoints;
            Reason = reason;
            RetryAfterSeconds = retryAfterSeconds;
        }

        public static MatchSendResult Accepted(string state, int totalPoints) => new MatchSendResult(MatchSendDisposition.Accepted, state, totalPoints, null, null);
        public static MatchSendResult AlreadyRecorded() => new MatchSendResult(MatchSendDisposition.AlreadyRecorded, "alreadyRecorded", 0, null, null);
        public static MatchSendResult Retry(string reason, double? retryAfterSeconds = null) => new MatchSendResult(MatchSendDisposition.Retry, null, 0, reason, retryAfterSeconds);
        public static MatchSendResult Permanent(string reason) => new MatchSendResult(MatchSendDisposition.Permanent, null, 0, reason, null);
        public static MatchSendResult Unauthorized(string reason) => new MatchSendResult(MatchSendDisposition.Unauthorized, null, 0, reason, null);

        public MatchSendDisposition Disposition { get; }
        public string State { get; }
        public int TotalPoints { get; }
        public string Reason { get; }
        public double? RetryAfterSeconds { get; }

        /// <summary>True when the entry leaves the queue whatever the reason (counted, or refused for good).</summary>
        public bool RemovesEntry => Disposition == MatchSendDisposition.Accepted
            || Disposition == MatchSendDisposition.AlreadyRecorded
            || Disposition == MatchSendDisposition.Permanent;
    }

    /// <summary>
    /// Sends one report. Classifies every transport, HTTP and envelope outcome; never throws for
    /// those. Throws <see cref="OperationCanceledException"/> only when the token fired or the
    /// session changed, in which case the caller must leave the entry untouched.
    /// </summary>
    public interface IMatchResultApi
    {
        Task<MatchSendResult> SendAsync(MatchReportEntry entry, CancellationToken cancellationToken);
    }
}
