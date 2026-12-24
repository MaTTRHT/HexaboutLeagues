using System;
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
    /// GET access to the Leagues API. Implementations return the envelope's <c>data</c> node on
    /// success and throw <see cref="LeagueApiException"/> for any transport, HTTP or envelope failure.
    /// </summary>
    public interface ILeagueApi
    {
        Task<JsonValue> GetAsync(string path, CancellationToken cancellationToken);
    }

    /// <summary>UnityWebRequest implementation of <see cref="ILeagueApi"/>; the only class that performs HTTP.</summary>
    public sealed class HttpLeagueApi : ILeagueApi
    {
        public const int TimeoutSeconds = 10;
        public const string PlayerIdHeader = "X-Player-Id";
        public const string AppVersionHeader = "X-App-Version";

        private const string NetworkMessage = "No connection. Check your network and retry.";
        private const string TimedOutMessage = "The server took too long to respond. Retry.";
        private const string UnauthorizedMessage = "Your session is no longer valid. Sign in again.";
        private const string ServerErrorMessage = "The server has a problem right now. Retry shortly.";
        private const string EnvelopeFailMessage = "The server could not complete the request. Retry.";
        private const string MalformedMessage = "The server sent an unexpected response. Retry.";

        private readonly string baseUrl;
        private readonly string appVersion;
        private readonly LeagueSession session;

        public HttpLeagueApi(string baseUrl, string appVersion, LeagueSession session)
        {
            this.baseUrl = baseUrl ?? throw new ArgumentNullException(nameof(baseUrl));
            this.appVersion = appVersion ?? throw new ArgumentNullException(nameof(appVersion));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public async Task<JsonValue> GetAsync(string path, CancellationToken cancellationToken)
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
                request = UnityWebRequest.Get(baseUrl.TrimEnd('/') + path);
                request.timeout = TimeoutSeconds;
                request.SetRequestHeader(PlayerIdHeader, playerId);
                request.SetRequestHeader(AppVersionHeader, appVersion);
            }
            catch (Exception e)
            {
                throw new LeagueApiException(LeagueApiErrorKind.InvalidConfiguration, "The server address is not usable.", e);
            }

            try
            {
                await SendAsync(request, cancellationToken);

                // Nothing that arrives after a sign-out, or for another sign-in, may be read.
                if (!session.IsCurrent(sessionVersion))
                {
                    throw new OperationCanceledException("The session changed while the request was in flight.");
                }

                return ReadEnvelope(request);
            }
            finally
            {
                request.Dispose();
            }
        }

        private static async Task SendAsync(UnityWebRequest request, CancellationToken cancellationToken)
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

        private static JsonValue ReadEnvelope(UnityWebRequest request)
        {
            long code = request.responseCode;
            if (code == 401)
            {
                throw new LeagueApiException(LeagueApiErrorKind.Unauthorized, UnauthorizedMessage);
            }

            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                bool timedOut = string.Equals(request.error, "Request timeout", StringComparison.OrdinalIgnoreCase);
                throw new LeagueApiException(timedOut ? LeagueApiErrorKind.TimedOut : LeagueApiErrorKind.Network, timedOut ? TimedOutMessage : NetworkMessage);
            }

            if (request.result == UnityWebRequest.Result.DataProcessingError || code != 200)
            {
                throw new LeagueApiException(code >= 500 || code == 408 || code == 429 ? LeagueApiErrorKind.ServerError : LeagueApiErrorKind.HttpError,
                    code >= 500 || code == 408 || code == 429 ? ServerErrorMessage : "The server sent an unexpected response (HTTP " + code + "). Retry.");
            }

            JsonValue root;
            try
            {
                root = JsonParser.Parse(request.downloadHandler != null ? request.downloadHandler.text : null);
            }
            catch (JsonFormatException)
            {
                throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
            }

            JsonValue status = root.Member("status");
            if (!status.TryGetString(out string statusText))
            {
                throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
            }

            // HTTP 200 is not success on its own: only the envelope decides.
            if (statusText != "success")
            {
                throw new LeagueApiException(LeagueApiErrorKind.EnvelopeFail, EnvelopeFailMessage);
            }

            return root.Member("data") ?? throw new LeagueApiException(LeagueApiErrorKind.MalformedResponse, MalformedMessage);
        }
    }
}
