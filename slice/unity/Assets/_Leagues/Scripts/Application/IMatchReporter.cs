using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// Boundary for match-result reporting. In this slice the only implementation is the mock;
    /// the future API client will implement the same port with a claim-only request (no points, no coins).
    /// </summary>
    public interface IMatchReporter
    {
        Task<MockReportStatus> SubmitAsync(CancellationToken cancellationToken);
    }
}
