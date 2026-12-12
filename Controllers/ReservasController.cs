using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;
using MiPulperiaDeBarrio.Services;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class ReservasController(
    PulperiaDbContext context,
    InventoryService inventoryService,
    CircuitBreakerService circuitBreaker) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        await inventoryService.ExpireAsync(cancellationToken);
        var reservations = await context.Reservas
            .AsNoTracking()
            .Include(item => item.Cliente)
            .Include(item => item.Sucursal)
            .Include(item => item.Producto)
            .OrderByDescending(item => item.CreadoEn)
            .ToListAsync(cancellationToken);
        return View(reservations);
    }

    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        ViewBag.Clientes = await context.Clientes.Where(item => item.Activo).OrderBy(item => item.Nombre).ToListAsync(cancellationToken);
        ViewBag.Sucursales = await context.Sucursales.Where(item => item.Activa).OrderBy(item => item.Nombre).ToListAsync(cancellationToken);
        ViewBag.Productos = await context.Productos.Where(item => item.Activo).OrderBy(item => item.Nombre).ToListAsync(cancellationToken);
        return View(new ReservationCreateViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        ReservationCreateViewModel model,
        CancellationToken cancellationToken)
    {
        if (circuitBreaker.IsOpen(model.SucursalId))
        {
            return CircuitErrorAsync(model);
        }
        if (model.Cantidad <= 0)
        {
            ModelState.AddModelError(nameof(model.Cantidad), "La cantidad debe ser mayor que cero.");
        }
        if (!ModelState.IsValid)
        {
            return await Create(cancellationToken);
        }

        try
        {
            await circuitBreaker.ExecuteAsync(
                model.SucursalId,
                token => inventoryService.CreateReservationAsync(
                    model.ClienteId,
                    model.SucursalId,
                    [(model.ProductoId, model.Cantidad)],
                    token),
                cancellationToken);
            await circuitBreaker.RecordSuccessAsync(model.SucursalId);
            TempData["Success"] = "Reserva creada correctamente.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception exception)
        {
            await circuitBreaker.PublishCurrentStatusAsync(model.SucursalId);
            ModelState.AddModelError(string.Empty, exception.Message);
            return await Create(cancellationToken);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Comprar(
        long id,
        int sucursalId,
        CancellationToken cancellationToken)
    {
        if (circuitBreaker.IsOpen(sucursalId))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");
        }

        try
        {
            await circuitBreaker.ExecuteAsync(
                sucursalId,
                token => inventoryService.PurchaseAsync(id, sucursalId, token),
                cancellationToken);
            await circuitBreaker.RecordSuccessAsync(sucursalId);
            TempData["Success"] = "La reserva se materializo en una compra.";
        }
        catch (Exception exception)
        {
            await circuitBreaker.PublishCurrentStatusAsync(sucursalId);
            if (circuitBreaker.IsOpen(sucursalId))
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");
            }
            TempData["Error"] = exception.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Expirar(CancellationToken cancellationToken)
    {
        var count = await inventoryService.ExpireAsync(cancellationToken);
        TempData["Success"] = $"Se cancelaron {count} reserva(s) vencida(s).";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult CircuitErrorAsync(ReservationCreateViewModel model)
    {
        ModelState.AddModelError(
            string.Empty,
            "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");
        return View("Create", model);
    }
}
