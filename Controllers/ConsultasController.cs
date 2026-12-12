using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;
using MiPulperiaDeBarrio.Services;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class ConsultasController(
    PulperiaDbContext context,
    CircuitBreakerService circuitBreaker) : Controller
{
    public async Task<IActionResult> Clientes(string? q, CancellationToken cancellationToken)
    {
        var query = context.Clientes.AsNoTracking().Where(item => item.Activo);
        if (!string.IsNullOrWhiteSpace(q))
        {
            query = query.Where(item =>
                EF.Functions.ILike(item.Nombre + " " + item.Apellidos, $"%{q}%"));
        }
        var clients = await query.OrderBy(item => item.Nombre).ThenBy(item => item.Apellidos).ToListAsync(cancellationToken);
        ViewBag.Query = q;
        return View(clients);
    }

    public async Task<IActionResult> ClienteDetalle(int id, CancellationToken cancellationToken)
    {
        var client = await context.Clientes.AsNoTracking().SingleOrDefaultAsync(item => item.ClienteId == id, cancellationToken);
        if (client is null) return NotFound();
        var reservations = await context.Reservas
            .AsNoTracking()
            .Include(item => item.Sucursal)
            .Include(item => item.Producto)
            .Where(item => item.ClienteId == id)
            .OrderByDescending(item => item.CreadoEn)
            .ToListAsync(cancellationToken);
        ViewBag.Cliente = client;
        return View(reservations);
}

    public async Task<IActionResult> Productos(string? q, CancellationToken cancellationToken)
    {
        var branches = await context.Sucursales
            .AsNoTracking()
            .OrderBy(item => item.Nombre)
            .ToListAsync(cancellationToken);
        var openBranchIds = branches
            .Where(item => circuitBreaker.IsOpen(item.SucursalId))
            .Select(item => item.SucursalId)
            .ToHashSet();
        var productsQuery = context.Productos.AsNoTracking().Where(item => item.Activo);
        if (!string.IsNullOrWhiteSpace(q))
        {
            productsQuery = productsQuery.Where(item => EF.Functions.ILike(item.Nombre, $"%{q}%"));
        }
        var products = await productsQuery.OrderBy(item => item.Nombre).ToListAsync(cancellationToken);
        var availableBranchIds = branches
            .Where(item => !openBranchIds.Contains(item.SucursalId))
            .Select(item => item.SucursalId)
            .ToArray();
        var productIds = products.Select(item => item.ProductoId).ToArray();
        var stocks = await context.InventarioSucursales
            .AsNoTracking()
            .Where(item => availableBranchIds.Contains(item.SucursalId) &&
                           productIds.Contains(item.ProductoId))
            .ToListAsync(cancellationToken);

        var stockLookup = stocks.ToDictionary(item => (item.ProductoId, item.SucursalId));
        var rows = products
            .SelectMany(product => branches.Select(branch =>
            {
                var open = openBranchIds.Contains(branch.SucursalId);
                stockLookup.TryGetValue((product.ProductoId, branch.SucursalId), out var stock);
                return new ProductBranchViewModel
                {
                    ProductoId = product.ProductoId,
                    Producto = product.Nombre,
                    SucursalId = branch.SucursalId,
                    Sucursal = branch.Nombre,
                    Disponible = stock?.CantidadDisponible ?? 0,
                    Reservada = stock?.CantidadReservada ?? 0,
                    CircuitBreakerOpen = open
                };
            }))
            .ToList();
        ViewBag.Query = q;
        return View(rows);
    }

    public async Task<IActionResult> Sucursales(CancellationToken cancellationToken)
    {
        var branches = await context.Sucursales
            .AsNoTracking()
            .OrderBy(item => item.Nombre)
            .ToListAsync(cancellationToken);
        ViewBag.Circuits = branches.ToDictionary(
            item => item.SucursalId,
            item => circuitBreaker.IsOpen(item.SucursalId));
        return View(branches);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Circuito(int sucursalId, bool abrir)
    {
        if (abrir) await circuitBreaker.RecordFailureAsync(sucursalId);
        else await circuitBreaker.RecordSuccessAsync(sucursalId);
        return RedirectToAction(nameof(Sucursales));
    }
}

