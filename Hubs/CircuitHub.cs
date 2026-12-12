using Microsoft.AspNetCore.SignalR;

namespace MiPulperiaDeBarrio.Hubs;

public sealed class CircuitHub : Hub;

public sealed record CircuitStatus(int SucursalId, bool IsOpen, string Message);
