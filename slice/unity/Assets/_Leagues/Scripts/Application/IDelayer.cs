using System.Threading;
using System.Threading.Tasks;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// Injected delay so tests never wait in real time; production uses Task.Delay.
    /// Lives in Application (pure Task API) so both the mock and future Infrastructure can use it.
    /// </summary>
    public interface IDelayer
    {
        Task WaitAsync(int milliseconds, CancellationToken cancellationToken);
    }

    /// <summary>Real-time implementation used by Composition.</summary>
    public sealed class TaskDelayDelayer : IDelayer
    {
        public Task WaitAsync(int milliseconds, CancellationToken cancellationToken)
        {
            return Task.Delay(milliseconds, cancellationToken);
        }
    }
}
