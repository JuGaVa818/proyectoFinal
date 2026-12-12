using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class SucursalesController(PulperiaDbContext context) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await context.Sucursales.AsNoTracking().OrderBy(item => item.Nombre).ToListAsync(cancellationToken));

    public IActionResult Create() => View(new Sucursal());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Sucursal sucursal, CancellationToken cancellationToken)
    {
        if (await SucursalDuplicadaAsync(sucursal, null, cancellationToken))
            ModelState.AddModelError(nameof(sucursal.Nombre), "Ya existe una sucursal con ese nombre y ubicacion.");
        if (!ModelState.IsValid) return View(sucursal);
        context.Sucursales.Add(sucursal);
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var sucursal = await context.Sucursales.FindAsync([id], cancellationToken);
        return sucursal is null ? NotFound() : View(sucursal);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Sucursal cambios, CancellationToken cancellationToken)
    {
        var sucursal = await context.Sucursales.FindAsync([id], cancellationToken);
        if (sucursal is null) return NotFound();
        if (await SucursalDuplicadaAsync(cambios, id, cancellationToken))
            ModelState.AddModelError(nameof(cambios.Nombre), "Ya existe una sucursal con ese nombre y ubicacion.");
        if (!ModelState.IsValid) { cambios.SucursalId = id; return View(cambios); }
        sucursal.Nombre = cambios.Nombre;
        sucursal.Provincia = cambios.Provincia;
        sucursal.Canton = cambios.Canton;
        sucursal.Distrito = cambios.Distrito;
        sucursal.Direccion = cambios.Direccion;
        sucursal.Telefono = cambios.Telefono;
        sucursal.Correo = cambios.Correo;
        sucursal.Activa = cambios.Activa;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEstado(int id, CancellationToken cancellationToken)
    {
        var sucursal = await context.Sucursales.FindAsync([id], cancellationToken);
        if (sucursal is null) return NotFound();
        sucursal.Activa = !sucursal.Activa;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> SucursalDuplicadaAsync(Sucursal sucursal, int? id, CancellationToken cancellationToken) =>
        context.Sucursales.AnyAsync(item => item.SucursalId != id && item.Nombre == sucursal.Nombre &&
            item.Provincia == sucursal.Provincia && item.Canton == sucursal.Canton && item.Distrito == sucursal.Distrito,
            cancellationToken);
}
