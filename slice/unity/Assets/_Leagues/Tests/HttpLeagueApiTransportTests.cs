using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Infrastructure;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Hexabout.Leagues.Tests
{
    /// <summary>
    /// Real HTTP against a loopback listener, so the transport layer is exercised without the stub:
    /// identity and version headers on every request, envelope-first success, typed failures, cancel.
    /// </summary>
    public class HttpLeagueApiTransportTests
    {
        private const string OkConfig = "{\"status\":\"success\",\"data\":{\"leaguesEnabled\":true,\"leagues\":{}},\"message\":\"\"}";

        [UnityTest]
        public IEnumerator SendsPlayerAndVersionHeadersAndReturnsEnvelopeData()
        {
            using (var server = new LoopbackServer())
            {
                server.Responses.Enqueue(new LoopbackServer.Response(200, OkConfig));
                var api = new HttpLeagueApi(server.BaseUrl, "0.1.0-test", LeagueSession.SignedIn("p-test"));

                Task<JsonValue> call = api.GetAsync("/v1/config", CancellationToken.None);
                while (!call.IsCompleted)
                {
                    yield return null;
                }

                Assert.That(call.IsFaulted, Is.False, call.Exception == null ? null : call.Exception.ToString());
                Assert.That(call.Result.Member("leaguesEnabled").Bool, Is.True);
                Assert.That(server.LastRequestPath, Is.EqualTo("/v1/config"));
                Assert.That(server.LastRequestHeaders["X-Player-Id"], Is.EqualTo("p-test"));
                Assert.That(server.LastRequestHeaders["X-App-Version"], Is.EqualTo("0.1.0-test"));
                Assert.That(server.RequestCount, Is.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator ServesEveryFailureModeTheContractDefines()
        {
            var cases = new List<(int status, string body, LeagueApiErrorKind kind)>
            {
                (200, "{\"status\":\"fail\",\"data\":null,\"message\":\"simulated failure\"}", LeagueApiErrorKind.EnvelopeFail),
                (200, "{\"data\":{}}", LeagueApiErrorKind.MalformedResponse),
                (200, "{\"status\":\"success\"}", LeagueApiErrorKind.MalformedResponse),
                (200, "not json", LeagueApiErrorKind.MalformedResponse),
                (200, "{\"status\":\"ok\",\"data\":{}}", LeagueApiErrorKind.EnvelopeFail),
                (500, "{\"status\":\"fail\",\"data\":null,\"message\":\"\"}", LeagueApiErrorKind.ServerError),
                (503, "", LeagueApiErrorKind.ServerError),
                (429, "", LeagueApiErrorKind.ServerError),
                (408, "", LeagueApiErrorKind.ServerError),
                (401, "{\"status\":\"fail\",\"data\":null,\"message\":\"missing X-Player-Id header\"}", LeagueApiErrorKind.Unauthorized),
                (404, "", LeagueApiErrorKind.HttpError),
            };

            using (var server = new LoopbackServer())
            {
                var api = new HttpLeagueApi(server.BaseUrl, "0.1.0-test", LeagueSession.SignedIn("p-test"));
                foreach ((int status, string body, LeagueApiErrorKind kind) in cases)
                {
                    server.Responses.Enqueue(new LoopbackServer.Response(status, body));

                    Task<LeagueApiException> failure = CaptureFailureAsync(api, "/v1/config");
                    while (!failure.IsCompleted)
                    {
                        yield return null;
                    }

                    Assert.That(failure.Result, Is.Not.Null, "expected a failure for HTTP " + status + " " + body);
                    Assert.That(failure.Result.Kind, Is.EqualTo(kind), "HTTP " + status + " " + body);
                    Assert.That(failure.Result.Message, Is.Not.Empty);
                }
            }
        }

        [UnityTest]
        public IEnumerator ConnectionRefusedIsANetworkFailure()
        {
            int freePort = FindFreePort();

            var api = new HttpLeagueApi("http://127.0.0.1:" + freePort, "0.1.0-test", LeagueSession.SignedIn("p-test"));

            Task<LeagueApiException> failure = CaptureFailureAsync(api, "/v1/config");
            var started = Stopwatch.StartNew();
            while (!failure.IsCompleted)
            {
                yield return null;
            }

            Assert.That(failure.Result, Is.Not.Null);
            Assert.That(failure.Result.Kind, Is.EqualTo(LeagueApiErrorKind.Network));
            Assert.That(started.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
        }

        [UnityTest]
        public IEnumerator CancellingAbortsARequestTheServerNeverAnswers()
        {
            using (var server = new LoopbackServer())
            {
                server.Responses.Enqueue(LoopbackServer.Response.Never);
                var api = new HttpLeagueApi(server.BaseUrl, "0.1.0-test", LeagueSession.SignedIn("p-test"));
                var token = new CancellationTokenSource();

                Task<JsonValue> call = api.GetAsync("/v1/leagues/me/leaderboard", token.Token);
                for (int i = 0; i < 5 && !server.RequestArrived; i++)
                {
                    yield return null;
                }

                Assert.That(server.RequestArrived, Is.True, "the request should have reached the server");
                var cancelledAt = Stopwatch.StartNew();
                token.Cancel();

                while (!call.IsCompleted)
                {
                    yield return null;
                }

                Assert.That(call.IsCanceled, Is.True, "cancel must end the request");
                Assert.That(cancelledAt.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
            }
        }

        [UnityTest]
        public IEnumerator SignOutWhileWaitingEndsTheRequest()
        {
            using (var server = new LoopbackServer())
            {
                server.Responses.Enqueue(LoopbackServer.Response.Never);
                var session = LeagueSession.SignedIn("p-test");
                var api = new HttpLeagueApi(server.BaseUrl, "0.1.0-test", session);

                Task<JsonValue> call = api.GetAsync("/v1/leagues/me/leaderboard", CancellationToken.None);
                for (int i = 0; i < 5 && !server.RequestArrived; i++)
                {
                    yield return null;
                }

                session.SignOut();

                while (!call.IsCompleted)
                {
                    yield return null;
                }

                Assert.That(call.IsCanceled, Is.True);

                // Nothing may be sent while signed out.
                Assert.That(server.RequestCount, Is.EqualTo(1));
                server.Responses.Enqueue(new LoopbackServer.Response(200, OkConfig));
                Task<LeagueApiException> refused = CaptureFailureAsync(api, "/v1/config");
                while (!refused.IsCompleted)
                {
                    yield return null;
                }

                Assert.That(refused.Result.Kind, Is.EqualTo(LeagueApiErrorKind.NoPlayer));
                Assert.That(server.RequestCount, Is.EqualTo(1), "a signed-out session must not reach the network");
            }
        }

        private static int FindFreePort()
        {
            // TcpListener is not IDisposable in this profile, so the probe is stopped explicitly.
            var probe = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                probe.Start();
                return ((IPEndPoint)probe.LocalEndpoint).Port;
            }
            finally
            {
                probe.Stop();
            }
        }

        private static async Task<LeagueApiException> CaptureFailureAsync(ILeagueApi api, string path)
        {
            try
            {
                await api.GetAsync(path, CancellationToken.None);
                return null;
            }
            catch (LeagueApiException e)
            {
                return e;
            }
        }

        /// <summary>Minimal loopback HTTP server answering scripted responses on a background thread.</summary>
        private sealed class LoopbackServer : IDisposable
        {
            public sealed class Response
            {
                public static readonly Response Never = new Response(0, null);

                public Response(int status, string body)
                {
                    Status = status;
                    Body = body;
                }

                public int Status { get; }
                public string Body { get; }
            }

            private readonly HttpListener listener = new HttpListener();
            private readonly CancellationTokenSource stopping = new CancellationTokenSource();
            private readonly Task worker;

            public Queue<Response> Responses { get; } = new Queue<Response>();
            public string BaseUrl { get; }
            public string LastRequestPath { get; private set; }
            public Dictionary<string, string> LastRequestHeaders { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public int RequestCount { get; private set; }
            public volatile bool RequestArrived;

            public LoopbackServer()
            {
                int port = FindFreePort();

                BaseUrl = "http://localhost:" + port;
                listener.Prefixes.Add(BaseUrl + "/");
                listener.Start();
                worker = Task.Run(() => ServeAsync());
            }

            private async Task ServeAsync()
            {
                while (!stopping.IsCancellationRequested)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await listener.GetContextAsync();
                    }
                    catch (Exception)
                    {
                        return;
                    }

                    RequestCount++;
                    RequestArrived = true;
                    LastRequestPath = context.Request.Url.AbsolutePath;
                    LastRequestHeaders.Clear();
                    foreach (string name in context.Request.Headers.AllKeys)
                    {
                        LastRequestHeaders[name] = context.Request.Headers[name];
                    }

                    Response scripted;
                    lock (Responses)
                    {
                        scripted = Responses.Count > 0 ? Responses.Dequeue() : new Response(500, "no scripted response");
                    }

                    // Status 0 = hold the connection open until the client gives up (slow server).
                    if (scripted.Status == 0)
                    {
                        continue;
                    }

                    try
                    {
                        byte[] payload = Encoding.UTF8.GetBytes(scripted.Body ?? string.Empty);
                        context.Response.StatusCode = scripted.Status;
                        context.Response.ContentType = "application/json";
                        context.Response.ContentLength64 = payload.Length;
                        await context.Response.OutputStream.WriteAsync(payload, 0, payload.Length);
                        context.Response.Close();
                    }
                    catch (Exception)
                    {
                        // The client aborted the connection; expected for the cancel test.
                    }
                }
            }

            public void Dispose()
            {
                stopping.Cancel();
                listener.Close();
                try
                {
                    worker.Wait(TimeSpan.FromSeconds(2));
                }
                catch (AggregateException)
                {
                    // Shutdown races are irrelevant to the test outcome.
                }
            }
        }
    }
}
