using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;
using MiPulperiaDeBarrio.Services;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class InventarioController(
    PulperiaDbContext context,
    InventoryService inventoryService,
    CircuitBreakerService circuitBreaker) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var inventory = await context.InventarioSucursales
            .AsNoTracking()
            .Include(item => item.Sucursal)
            .Include(item => item.Producto)
            .OrderBy(item => item.Sucursal!.Nombre)
            .ThenBy(item => item.Producto!.Nombre)
            .ToListAsync(cancellationToken);
        return View(inventory);
    }

    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        ViewBag.Sucursales = await context.Sucursales
            .Where(item => item.Activa)
            .OrderBy(item => item.Nombre)
            .ToListAsync(cancellationToken);
        ViewBag.Productos = await context.Productos
            .Where(item => item.Activo)
            .OrderBy(item => item.Nombre)
            .ToListAsync(cancellationToken);
        return View(new InventoryCreateViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        InventoryCreateViewModel model,
        CancellationToken cancellationToken)
    {
        if (circuitBreaker.IsOpen(model.SucursalId))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");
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
                token => inventoryService.AddInventoryAsync(
                    model.SucursalId,
                    [(model.ProductoId, model.Cantidad)],
                    token),
                cancellationToken);
            await circuitBreaker.RecordSuccessAsync(model.SucursalId);
            TempData["Success"] = "Ingreso de inventario registrado.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception exception)
        {
            await circuitBreaker.PublishCurrentStatusAsync(model.SucursalId);
            if (circuitBreaker.IsOpen(model.SucursalId))
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    "Agency temporarily unavailable. Our system is optimizing connection. Retrying soon.");
            }
            ModelState.AddModelError(string.Empty, exception.Message);
            return await Create(cancellationToken);
        }
    }
}
