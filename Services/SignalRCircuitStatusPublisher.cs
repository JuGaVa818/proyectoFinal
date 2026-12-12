using Microsoft.AspNetCore.SignalR;
using MiPulperiaDeBarrio.Hubs;

namespace MiPulperiaDeBarrio.Services;

public sealed class SignalRCircuitStatusPublisher(IHubContext<CircuitHub> hubContext)
    : ICircuitStatusPublisher
{
    public Task PublishAsync(int sucursalId, bool isOpen) =>
        hubContext.Clients.All.SendAsync(
            "CircuitStatusChanged",
            new CircuitStatus(
                sucursalId,
                isOpen,
                isOpen
                    ? "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon."
                    : string.Empty));
}
