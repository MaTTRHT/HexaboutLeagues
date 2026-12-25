using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using UnityEngine;
using UnityEngine.Networking;

namespace Hexabout.Leagues.Infrastructure
{
    public enum LeagueApiErrorKind
    {
        InvalidConfiguration,
        NoPlayer,
        Network,
        TimedOut,
        Unauthorized,
        ServerError,
        HttpError,
        EnvelopeFail,
        MalformedResponse
    }

    /// <summary>A request that cannot be treated as success. <see cref="Message"/> is safe to show to the player.</summary>
    public sealed class LeagueApiException : Exception
    {
        public LeagueApiException(LeagueApiErrorKind kind, string message, Exception inner = null) : base(message, inner)
        {
            Kind = kind;
        }

        public LeagueApiErrorKind Kind { get; }
    }

    /// <summary>
    /// A raw answer, for callers that classify responses themselves (the report queue).
    /// <see cref="TransportFailure"/> is set when no HTTP status arrived; <see cref="Body"/> is null
    /// when the body could not be read as JSON.
    /// </summary>
    public sealed class LeagueApiResponse
    {
        public long StatusCode { get; }
        public LeagueApiErrorKind? TransportFailure { get; }
        public string RetryAfterHeader { get; }
        public JsonValue Body { get; }

        public LeagueApiResponse(long statusCode, LeagueApiErrorKind? transportFailure, string retryAfterHeader, JsonValue body)
        {
            StatusCode = statusCode;
            TransportFailure = transportFailure;
            RetryAfterHeader = retryAfterHeader;
            Body = body;
        }
    }

    /// <summary>
    /// Access to the Leagues API. <see cref="GetAsync"/> returns the envelope's <c>data</c> node on
    /// success and throws <see cref="LeagueApiException"/> for any transport, HTTP or envelope failure.
    /// <see cref="PostAsync"/> returns the raw answer for the caller to classify.
    /// </summary>
    public interface ILeagueApi
    {
        Task<JsonValue> GetAsync(string path, CancellationToken cancellationToken);

        Task<LeagueApiResponse> PostAsync(string path, string jsonBody, CancellationToken cancellationToken);
    }

    /// <summary>UnityWebRequest implementation of <see cref="ILeagueApi"/>; the only class that performs HTTP.</summary>
    public sealed class HttpLeagueApi : ILeagueApi
    {
        public const int TimeoutSeconds = 10;
        public const string PlayerIdHeader = "X-Player-Id";
        public const string AppVersionHeader = "X-App-Version";
        public const string PlatformHeader = "X-Platform";

        private const string NetworkMessage = "No connection. Check your network and retry.";
        private const string TimedOutMessage = "The server took too long to respond. Retry.";
        private const string UnauthorizedMessage = "Your session is no longer valid. Sign in again.";
        private const string ServerErrorMessage = "The server has a problem right now. Retry shortly.";
        private const string EnvelopeFailMessage = "The server could not complete the request. Retry.";
        private const string MalformedMessage = "The server sent an unexpected response. Retry.";

        private readonly string baseUrl;
        private readonly string appVersion;
        private readonly string platform;
        private readonly LeagueSession session;

        public HttpLeagueApi(string baseUrl, string appVersion, LeagueSession session, string platform = null)
        {
            this.baseUrl = baseUrl ?? throw new ArgumentNullException(nameof(baseUrl));
            this.appVersion = appVersion ?? throw new ArgumentNullException(nameof(appVersion));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.platform = string.IsNullOrEmpty(platform) ? UnityEngine.Application.platform.ToString() : platform;
        }

        public async Task<JsonValue> GetAsync(string path, CancellationToken cancellationToken)
        {
            LeagueApiResponse response = await SendAsync("GET", path, null, cancellationToken);

            if (response.TransportFailure.HasValue)
            {
                throw new LeagueApiException(response.TransportFailure.Value, MessageFor(response.TransportFailure.Value, response.StatusCode));
            }

            return ReadEnvelope(response);
        }

        public Task<LeagueApiResponse> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
        {
            return SendAsync("POST", path, jsonBody ?? throw new ArgumentNullException(nameof(jsonBody)), cancellationToken);
        }

        private async Task<LeagueApiResponse> SendAsync(string method, string path, string jsonBody, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int sessionVersion = session.Version;
            string playerId = session.PlayerId;
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new LeagueApiException(LeagueApiErrorKind.NoPlayer, "No player is signed in.");
            }

            UnityWebRequest request;
            try
            {
                request = new UnityWebRequest(baseUrl.TrimEnd('/') + path, method);
                request.timeout = TimeoutSeconds;
                request.downloadHandler = new DownloadHandlerBuffer();
                if (jsonBody != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
                    request.SetRequestHeader("Content-Type", "application/json");
                }

                // Read from the session at send time, so a report is never sent under a stale identity.
                request.SetRequestHeader(PlayerIdHeader, playerId);
                request.SetRequestHeader(AppVersionHeader, appVersion);
                request.SetRequestHeader(PlatformHeader, platform);
                request.SetRequestHeader("Accept", "application/json");
            }
            catch (Exception e)
            {
                throw new LeagueApiException(LeagueApiErrorKind.InvalidConfiguration, "The server address is not usable.", e);
            }

            try
            {
                await SendRequestAsync(request, cancellationToken);

                // Nothing that arrives after a sign-out, or for another sign-in, may be read.
                if (!session.IsCurrent(sessionVersion))
                {
                    throw new OperationCanceledException("The session changed while the request was in flight.");
                }

                return Read(request);
            }
            finally
            {
                request.Dispose();
            }
        }

        private static async Task SendRequestAsync(UnityWebRequest request, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<bool>();
            CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            SynchronizationContext mainThread = SynchronizationContext.Current;
            int mainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;

            // Abort() is a Unity call: run it on the main thread even if the token fires elsewhere.
            void Abort()
            {
                if (!request.isDone)
                {
                    request.Abort();
                }
            }

            CancellationTokenRegistration registration = linked.Token.Register(() =>
            {
                if (System.Threading.Thread.CurrentThread.ManagedThreadId == mainThreadId || mainThread == null)
                {
                    Abort();
                }
                else
                {
                    mainThread.Post(_ => Abort(), null);
                }
            });

            try
            {
                AsyncOperation operation = request.SendWebRequest();
                operation.completed += _ => completion.TrySetResult(true);
                await completion.Task;
            }
            catch (Exception e)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException("The request was cancelled.", e);
                }

                throw new LeagueApiException(LeagueApiErrorKind.Network, NetworkMessage, e);
            }
            finally
            {
                registration.Dispose();
                linked.Dispose();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        /// <summary>The kind of failure that leaves no usable HTTP answer, or null when one arrived.</summary>
        private static LeagueApiErrorKind? TransportFailureOf(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                return string.Equals(request.error, "Request timeout", StringComparison.OrdinalIgnoreCase)
                    ? LeagueApiErrorKind.TimedOut
                    : LeagueApiErrorKind.Network;
            }

            if (request.result == UnityWebRequest.Result.DataProcessingError)
            {
                return LeagueApiErrorKind.MalformedResponse;
            }

            return null;
        }

        private static LeagueApiResponse Read(UnityWebRequest request)
        {
            long code = request.responseCode;
            LeagueApiErrorKind? transportFailure = TransportFailureOf(request);
            string retryAfter = null;
            JsonValue body = null;

            if (transportFailure == null)
            {
                try
                {
                    retryAfter = request.GetResponseHeader("Retry-After");
                    string text = request.downloadHandler != null ? request.downloadHandler.text : null;
                    body = text != null ? JsonParser.Parse(text) : null;
                }
                catch (JsonFormatException)
                {
                    body = null; // unreadable: the caller treats it as such
                }
                catch (UnityException)
                {
                    body = null;
                }
            }

            return new LeagueApiResponse(code, transportFailure, retryAfter, body);
        }

        /// <summary>Envelope check for GET: HTTP 200 is not success on its own, only the envelope decides.</summary>
        private static JsonValue ReadEnvelope(LeagueApiResponse response)
        {
            long code = response.StatusCode;
            if (code == 401)
            {
                throw new LeagueApiException(LeagueApiErrorKind.Unauthorized, UnauthorizedMessage);
            }

            bool retryableStatus = code >= 500 || code == 408 || code == 429;
            if (response.TransportFailure == LeagueApiErrorKind.MalformedResponse || code != 200)
            {
                throw new LeagueApiException(
                    retryableStatus ? LeagueApiErrorKind.ServerError : LeagueApiErrorKind.HttpError,
                    retryableStatus ? ServerErrorMessage : "The server sent an unexpected response (HTTP " + code + "). Retry.");
            }

            if (response.Body == null)
            {
                throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
            }

            if (!response.Body.Member("status").TryGetString(out string statusText))
            {
                throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
            }

            if (statusText != "success")
            {
                throw new LeagueApiException(LeagueApiErrorKind.EnvelopeFail, EnvelopeFailMessage);
            }

            return response.Body.Member("data") ?? throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
        }

        private static string MessageFor(LeagueApiErrorKind kind, long code)
        {
            switch (kind)
            {
                case LeagueApiErrorKind.TimedOut:
                    return TimedOutMessage;
                case LeagueApiErrorKind.Unauthorized:
                    return UnauthorizedMessage;
                default:
                    return NetworkMessage;
            }
        }
    }
}
