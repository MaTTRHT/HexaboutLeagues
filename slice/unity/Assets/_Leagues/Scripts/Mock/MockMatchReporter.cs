using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Mock
{
    /// <summary>
    /// Local simulation of match reporting: cycles pending → submitted → failed.
    /// Sends nothing, awards nothing and assumes no scoring rule; it exists so the status
    /// area that the future report flow will use can be demonstrated.
    /// </summary>
    public sealed class MockMatchReporter : IMatchReporter
    {
        private int submissionCount;

        public Task<MockReportStatus> SubmitAsync(CancellationToken cancellationToken)
        {
            var status = (MockReportStatus)(submissionCount++ % 3);
            return Task.FromResult(status);
        }
    }
}
