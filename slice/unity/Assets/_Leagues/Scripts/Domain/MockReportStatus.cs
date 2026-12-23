namespace Hexabout.Leagues.Domain
{
    /// <summary>
    /// Presentation-only status of the local match-report simulation.
    /// Not a queue and not a real submission state; no request is ever sent in this slice.
    /// </summary>
    public enum MockReportStatus
    {
        Pending,
        Submitted,
        Failed
    }
}
