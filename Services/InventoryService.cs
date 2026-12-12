using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;
using Npgsql;

namespace MiPulperiaDeBarrio.Services;

public sealed class InventoryService(
    PulperiaDbContext context,
    CircuitBreakerService circuitBreaker,
    ClientPenaltyService penaltyService)
{
    public async Task AddInventoryAsync(
        int sucursalId,
        IReadOnlyCollection<(int ProductoId, int Cantidad)> lines,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0) throw new InvalidOperationException("Debe agregar al menos un producto.");
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var line in lines)
        {
            if (line.Cantidad <= 0) throw new InvalidOperationException("La cantidad debe ser mayor que cero.");
            var folio = "ING-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO user_03.ingresos_inventario (folio, sucursal_id, producto_id, cantidad, referencia) VALUES ({folio}, {sucursalId}, {line.ProductoId}, {line.Cantidad}, {"Ingreso desde el sistema"})",
                cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Reserva> CreateReservationAsync(
        int clienteId,
        int sucursalId,
        IReadOnlyCollection<(int ProductoId, int Cantidad)> lines,
        CancellationToken cancellationToken)
    {
        if (lines.Count != 1)
            throw new InvalidOperationException("El esquema user_03 registra un producto por reserva. Cree una reserva por cada producto.");
        if (penaltyService.IsBanned(clienteId))
            throw new InvalidOperationException("El cliente esta temporalmente bloqueado por reservas vencidas sin compra.");
        if (circuitBreaker.IsOpen(sucursalId))
            throw new InvalidOperationException("Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");

        var line = lines.Single();
        if (line.Cantidad <= 0) throw new InvalidOperationException("La cantidad debe ser mayor que cero.");
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var reserva = new Reserva
        {
            Codigo = $"RES-{Guid.NewGuid():N}".ToUpperInvariant(),
            ClienteId = clienteId,
            SucursalId = sucursalId,
            ProductoId = line.ProductoId,
            Cantidad = line.Cantidad,
            Estado = "RESERVADO"
        };
        context.Reservas.Add(reserva);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return reserva;
    }

    public async Task PurchaseAsync(long reservaId, int sucursalId, CancellationToken cancellationToken)
    {
        var reserva = await context.Reservas
            .SingleOrDefaultAsync(item => item.ReservaId == reservaId, cancellationToken)
            ?? throw new InvalidOperationException("La reserva no existe.");
        if (reserva.SucursalId != sucursalId)
            throw new InvalidOperationException("La reserva no pertenece a la sucursal indicada.");
        if (reserva.Estado != "RESERVADO")
            throw new InvalidOperationException("Solo se puede comprar una reserva activa.");
        if (reserva.VenceEn <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("La reserva vencio y no puede materializarse.");
        reserva.Estado = "COMPRADO";
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> ExpireAsync(CancellationToken cancellationToken)
    {
        var expiredClients = await circuitBreaker.ExecuteAsync(0, async token =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var clientIds = await context.Reservas.AsNoTracking()
                .Where(item => item.Estado == "RESERVADO" && item.VenceEn <= DateTimeOffset.UtcNow)
                .Select(item => item.ClienteId).Distinct().ToListAsync(token);

            var connection = (NpgsqlConnection)context.Database.GetDbConnection();
            await using var command = new NpgsqlCommand(
                "UPDATE user_03.reservas SET estado = 'CANCELADO' WHERE estado = 'RESERVADO' AND vence_en <= now() RETURNING cliente_id",
                connection,
                (NpgsqlTransaction)transaction.GetDbTransaction());
            var updatedClientIds = new List<int>();
            await using (var reader = await command.ExecuteReaderAsync(token))
            {
                while (await reader.ReadAsync(token)) updatedClientIds.Add(reader.GetInt32(0));
            }
            await transaction.CommitAsync(token);
            return updatedClientIds;
        }, cancellationToken);

        foreach (var clientId in expiredClients.Distinct()) penaltyService.RecordCancellation(clientId);
        return expiredClients.Count;
    }
}
