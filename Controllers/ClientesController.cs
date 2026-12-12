using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class ClientesController(PulperiaDbContext context) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await context.Clientes.AsNoTracking().OrderBy(item => item.Apellidos).ThenBy(item => item.Nombre).ToListAsync(cancellationToken));

    public IActionResult Create() => View(new Cliente());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Cliente cliente, CancellationToken cancellationToken)
    {
        if (await CorreoEnUsoAsync(cliente.Correo, null, cancellationToken))
            ModelState.AddModelError(nameof(cliente.Correo), "Ya existe un cliente registrado con este correo.");
        if (!ModelState.IsValid) return View(cliente);
        context.Clientes.Add(cliente);
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var cliente = await context.Clientes.FindAsync([id], cancellationToken);
        return cliente is null ? NotFound() : View(cliente);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Cliente cambios, CancellationToken cancellationToken)
    {
        var cliente = await context.Clientes.FindAsync([id], cancellationToken);
        if (cliente is null) return NotFound();
        if (await CorreoEnUsoAsync(cambios.Correo, id, cancellationToken))
            ModelState.AddModelError(nameof(cambios.Correo), "Ya existe un cliente registrado con este correo.");
        if (!ModelState.IsValid) { cambios.ClienteId = id; return View(cambios); }
        cliente.Nombre = cambios.Nombre;
        cliente.Apellidos = cambios.Apellidos;
        cliente.Correo = cambios.Correo;
        cliente.Telefono = cambios.Telefono;
        cliente.Activo = cambios.Activo;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEstado(int id, CancellationToken cancellationToken)
    {
        var cliente = await context.Clientes.FindAsync([id], cancellationToken);
        if (cliente is null) return NotFound();
        cliente.Activo = !cliente.Activo;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> CorreoEnUsoAsync(string correo, int? id, CancellationToken cancellationToken) =>
        context.Clientes.AnyAsync(item => item.ClienteId != id && EF.Functions.ILike(item.Correo, correo), cancellationToken);
}
