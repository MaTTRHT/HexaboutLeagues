namespace HexaboutLeagues.Stub;

/// <summary>Failure modes the stub can be told to exhibit (D21).</summary>
public enum FailureMode
{
    Normal,
    Slow,
    Http500,
    StatusFail,
    LostResponse,
}

/// <summary>Which API surface a failure mode applies to.</summary>
public enum StubEndpoint
{
    Config,
    Leaderboard,
    Result,
}

/// <summary>
/// Per-endpoint failure-mode state, switchable at runtime without restarting
/// (a restart would wipe in-memory state — D21).
/// </summary>
public sealed class FailureModes
{
    private readonly object _lock = new();
    private readonly Dictionary<StubEndpoint, FailureMode> _modes = new()
    {
        [StubEndpoint.Config] = FailureMode.Normal,
        [StubEndpoint.Leaderboard] = FailureMode.Normal,
        [StubEndpoint.Result] = FailureMode.Normal,
    };
    private readonly Dictionary<StubEndpoint, int> _slowSeconds = new()
    {
        [StubEndpoint.Config] = 10,
        [StubEndpoint.Leaderboard] = 10,
        [StubEndpoint.Result] = 10,
    };

    public FailureMode ModeOf(StubEndpoint endpoint)
    {
        lock (_lock) return _modes[endpoint];
    }

    public int SlowSeconds(StubEndpoint endpoint)
    {
        lock (_lock) return _slowSeconds[endpoint];
    }

    public bool TrySet(StubEndpoint endpoint, FailureMode mode, int? slowSeconds)
    {
        lock (_lock)
        {
            _modes[endpoint] = mode;
            if (slowSeconds is > 0) _slowSeconds[endpoint] = slowSeconds.Value;
        }
        return true;
    }

    public string Describe(StubEndpoint endpoint) =>
        $"{NameOf(endpoint)}:{NameOf(ModeOf(endpoint))}";

    public object Snapshot()
    {
        lock (_lock)
        {
            return new
            {
                config = NameOf(_modes[StubEndpoint.Config]),
                leaderboard = NameOf(_modes[StubEndpoint.Leaderboard]),
                result = NameOf(_modes[StubEndpoint.Result]),
                slowSeconds = new
                {
                    config = _slowSeconds[StubEndpoint.Config],
                    leaderboard = _slowSeconds[StubEndpoint.Leaderboard],
                    result = _slowSeconds[StubEndpoint.Result],
                },
            };
        }
    }

    public static bool TryParseEndpoint(string raw, out StubEndpoint endpoint)
    {
        endpoint = raw.Trim().ToLowerInvariant() switch
        {
            "config" => StubEndpoint.Config,
            "leaderboard" => StubEndpoint.Leaderboard,
            "result" => StubEndpoint.Result,
            _ => StubEndpoint.Config,
        };
        return IsValid(raw);
        static bool IsValid(string r) => r.Trim().ToLowerInvariant() is "config" or "leaderboard" or "result";
    }

    public static bool TryParseMode(string raw, out FailureMode mode)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "normal": mode = FailureMode.Normal; return true;
            case "slow": mode = FailureMode.Slow; return true;
            case "http500": mode = FailureMode.Http500; return true;
            case "status-fail": mode = FailureMode.StatusFail; return true;
            case "lost-response": mode = FailureMode.LostResponse; return true;
            default: mode = FailureMode.Normal; return false;
        }
    }

    public static string NameOf(StubEndpoint endpoint) => endpoint switch
    {
        StubEndpoint.Config => "config",
        StubEndpoint.Leaderboard => "leaderboard",
        StubEndpoint.Result => "result",
        _ => endpoint.ToString(),
    };

    public static string NameOf(FailureMode mode) => mode switch
    {
        FailureMode.Normal => "normal",
        FailureMode.Slow => "slow",
        FailureMode.Http500 => "http500",
        FailureMode.StatusFail => "status-fail",
        FailureMode.LostResponse => "lost-response",
        _ => mode.ToString(),
    };
}
