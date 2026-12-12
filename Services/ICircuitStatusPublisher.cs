namespace MiPulperiaDeBarrio.Services;

public interface ICircuitStatusPublisher
{
    Task PublishAsync(int sucursalId, bool isOpen);
}
