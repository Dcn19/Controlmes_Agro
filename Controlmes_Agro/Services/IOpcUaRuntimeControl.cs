// Services/IOpcUaRuntimeControl.cs
using System.Threading;
using System.Threading.Tasks;

namespace Controlmes_Agro.OpcUa
{
    public interface IOpcUaRuntimeControl
    {
        bool IsRunning { get; }
        Task StartAsync(CancellationToken ct = default);
        Task StopAsync(CancellationToken ct = default);
    }
}
