using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Infrastructure
{
    /// <summary>
    /// Builds the request for one report. The body carries claims only: outcome, opponent and
    /// times. Points and coins are never sent; the server computes them.
    /// </summary>
    public static class MatchReportRequest
    {
        public static string PathFor(string matchId)
        {
            return "/v1/matches/" + Uri.EscapeDataString(matchId) + "/result";
        }

        /// <summary>Deterministic: the same entry always produces the same body, so a retry resends it unchanged.</summary>
        public static string BuildBody(MatchReportEntry entry)
        {
            // The stub reads claimedOutcome/startedAtUtc (docs/contracts/api-contract.md); the
            // contract names are sent as well and ignored by it. Both carry the same values.
            var builder = new StringBuilder(256);
            builder.Append("{\"reportId\":\"").Append(Escape(entry.ReportId))
                .Append("\",\"opponentId\":\"").Append(Escape(entry.OpponentId))
                .Append("\",\"outcome\":\"").Append(Escape(entry.Outcome))
                .Append("\",\"finishedAt\":\"").Append(Escape(entry.FinishedAtUtc))
                .Append("\",\"claimedOutcome\":\"").Append(Escape(entry.Outcome))
                .Append("\",\"startedAtUtc\":\"").Append(Escape(entry.FinishedAtUtc))
                .Append("\"}");
            return builder.ToString();
        }

        private static string Escape(string value)
        {
            var builder = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            return builder.ToString();
        }
    }

    /// <summary>Turns one raw answer into a send result. HTTP 200 is never success on its own.</summary>
    public static class MatchResultClassifier
    {
        public static MatchSendResult Classify(LeagueApiResponse response, DateTime utcNow)
        {
            if (response == null)
            {
                return MatchSendResult.Retry("no response");
            }

            double? retryAfter = RetryAfterHeader.Seconds(response.RetryAfterHeader, utcNow);

            // No HTTP answer at all: network, timeout or an unreadable transfer. Retry.
            if (response.TransportFailure == LeagueApiErrorKind.Network || response.TransportFailure == LeagueApiErrorKind.TimedOut)
            {
                return MatchSendResult.Retry(response.TransportFailure.Value.ToString(), retryAfter);
            }

            long code = response.StatusCode;
            if (code == 401 || response.TransportFailure == LeagueApiErrorKind.Unauthorized)
            {
                return MatchSendResult.Unauthorized("401");
            }

            if (response.TransportFailure.HasValue)
            {
                return MatchSendResult.Retry(response.TransportFailure.Value.ToString(), retryAfter);
            }

            bool retryableStatus = code >= 500 || code == 408 || code == 429;
            bool definiteStatus = code >= 200 && code < 300 || (code >= 400 && code < 500 && code != 408 && code != 429);

            // Unreadable body: never shown as success. With a definite status (2xx, or a 4xx that is
            // not 408/429) the status alone decides; otherwise nothing definite arrived, so retry.
            if (response.Body == null)
            {
                return definiteStatus
                    ? MatchSendResult.Permanent("unreadable response (HTTP " + code + ")")
                    : MatchSendResult.Retry("unreadable response (HTTP " + code + ")", retryableStatus ? retryAfter : null);
            }

            string status = response.Body.Member("status").TryGetString(out string statusText) ? statusText : null;
            JsonValue error = response.Body.Member("error");
            bool hasRetryableFlag = error.Member("retryable") != null && error.Member("retryable").Kind == JsonKind.Bool;
            bool retryableFlag = hasRetryableFlag && error.Member("retryable").Bool;

            if (status == "success")
            {
                // The HTTP status is checked first: a 5xx with a success-looking body is not a success.
                if (code != 200)
                {
                    return retryableStatus
                        ? MatchSendResult.Retry("HTTP " + code + " with a success envelope", retryAfter)
                        : MatchSendResult.Permanent("HTTP " + code + " with a success envelope");
                }

                JsonValue data = response.Body.Member("data");
                if (data == null || data.Kind != JsonKind.Object)
                {
                    return MatchSendResult.Retry("success envelope without data");
                }

                if (data.Member("duplicate").Kind == JsonKind.Bool && data.Member("duplicate").Bool)
                {
                    return MatchSendResult.AlreadyRecorded();
                }

                if (!data.Member("state").TryGetString(out string state))
                {
                    return MatchSendResult.Retry("success envelope without a state");
                }

                switch (state)
                {
                    case "provisional":
                    case "confirmed":
                        data.Member("totalPoints").TryGetInteger(out int totalPoints);
                        if (totalPoints == 0)
                        {
                            data.Member("leaguePoints").TryGetInteger(out totalPoints);
                        }

                        return MatchSendResult.Accepted(state, totalPoints);

                    // The server already has this exact claim: a success that recounts nothing.
                    case "alreadyRecorded":
                        return MatchSendResult.AlreadyRecorded();

                    // Refused for good. Never retried: a retry could not change the answer.
                    case "conflict":
                    case "rejected":
                    case "rejected-late":
                        return MatchSendResult.Permanent(state);

                    default:
                        // An unknown state is not understood, so it is not success. Retry: the
                        // contract is additive-only, so a new state will arrive with an updated client.
                        return MatchSendResult.Retry("unknown state '" + state + "'");
                }
            }

            if (status == "fail")
            {
                string codeText = error.Member("code").TryGetString(out string c) ? c : "fail";
                if (hasRetryableFlag)
                {
                    return retryableFlag ? MatchSendResult.Retry(codeText, retryAfter) : MatchSendResult.Permanent(codeText);
                }

                // Without the flag (the stub): 200 + fail is a server-side failure, never a refusal
                // of this report, so it is retried; otherwise the HTTP status decides.
                bool retry = code == 200 || retryableStatus;
                return retry ? MatchSendResult.Retry(codeText, retryAfter) : MatchSendResult.Permanent(codeText);
            }

            // No recognizable envelope at all: unreadable, so retry.
            return MatchSendResult.Retry("response without an envelope", retryableStatus ? retryAfter : null);
        }
    }

    public static class RetryAfterHeader
    {
        /// <summary>Seconds the server asked to wait, from a delta-seconds or HTTP-date value; null when absent or unusable.</summary>
        public static double? Seconds(string header, DateTime utcNow)
        {
            if (string.IsNullOrWhiteSpace(header))
            {
                return null;
            }

            string value = header.Trim();
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
            {
                return seconds;
            }

            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces, out DateTime when))
            {
                return Math.Max(0d, (when.ToUniversalTime() - utcNow).TotalSeconds);
            }

            return null;
        }
    }

    /// <summary>Sends one report through <see cref="ILeagueApi"/> and classifies the answer.</summary>
    public sealed class HttpMatchResultApi : IMatchResultApi
    {
        private readonly ILeagueApi api;
        private readonly LeagueSession session;
        private readonly IClock clock;

        public HttpMatchResultApi(ILeagueApi api, LeagueSession session, IClock clock = null)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.clock = clock ?? new SystemClock();
        }

        public async Task<MatchSendResult> SendAsync(MatchReportEntry entry, CancellationToken cancellationToken)
        {
            if (entry == null || !entry.IsValid())
            {
                throw new ArgumentException("The report is incomplete.", nameof(entry));
            }

            // The identity comes from the session header, never from the entry: a report that is
            // not the signed-in player's cannot be sent under this session.
            if (!entry.IsOwnedBy(session.PlayerId))
            {
                throw new InvalidOperationException("A report owned by another player cannot be sent.");
            }

            LeagueApiResponse response;
            try
            {
                response = await LeagueRequests.PostForCurrentSessionAsync(api, session, MatchReportRequest.PathFor(entry.MatchId), MatchReportRequest.BuildBody(entry), cancellationToken);
            }
            catch (LeagueApiException e)
            {
                // Only raised before anything left the device (no player, unusable address).
                return e.Kind == LeagueApiErrorKind.Unauthorized
                    ? MatchSendResult.Unauthorized(e.Message)
                    : MatchSendResult.Retry(e.Kind.ToString());
            }

            return MatchResultClassifier.Classify(response, clock.UtcNow);
        }
    }
}
