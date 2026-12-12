using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Controllers;

public sealed class ProductosController(PulperiaDbContext context) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var productos = await context.Productos
            .AsNoTracking()
            .OrderBy(item => item.Nombre)
            .ToListAsync(cancellationToken);
        return View(productos);
    }

    public IActionResult Create() => View(new Producto());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("Codigo,Nombre,Descripcion,Categoria,Atributos,Precio,MaxReservaUnidades,MaxReservaHoras,ExistenciaMinima,Activo")]
        Producto producto,
        CancellationToken cancellationToken)
    {
        ValidateAttributes(producto);
        if (await CodigoEnUsoAsync(producto.Codigo, null, cancellationToken))
        {
            ModelState.AddModelError(nameof(producto.Codigo), "Este cÃ³digo de producto ya estÃ¡ registrado.");
        }

        if (!ModelState.IsValid)
        {
            return View(producto);
        }

        context.Productos.Add(producto);
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var producto = await context.Productos.FindAsync([id], cancellationToken);
        return producto is null ? NotFound() : View(producto);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id,
        [Bind("Codigo,Nombre,Descripcion,Categoria,Atributos,Precio,MaxReservaUnidades,MaxReservaHoras,ExistenciaMinima,Activo")]
        Producto cambios,
        CancellationToken cancellationToken)
    {
        var producto = await context.Productos.FindAsync([id], cancellationToken);
        if (producto is null)
        {
            return NotFound();
        }

        ValidateAttributes(cambios);
        if (await CodigoEnUsoAsync(cambios.Codigo, id, cancellationToken))
        {
            ModelState.AddModelError(nameof(cambios.Codigo), "Este cÃ³digo de producto ya estÃ¡ registrado.");
        }

        if (!ModelState.IsValid)
        {
            cambios.ProductoId = id;
            return View(cambios);
        }

        producto.Codigo = cambios.Codigo;
        producto.Nombre = cambios.Nombre;
        producto.Descripcion = cambios.Descripcion;
        producto.Categoria = cambios.Categoria;
        producto.Atributos = cambios.Atributos;
        producto.Precio = cambios.Precio;
        producto.MaxReservaUnidades = cambios.MaxReservaUnidades;
        producto.MaxReservaHoras = cambios.MaxReservaHoras;
        producto.ExistenciaMinima = cambios.ExistenciaMinima;
        producto.Activo = cambios.Activo;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEstado(int id, CancellationToken cancellationToken)
    {
        var producto = await context.Productos.FindAsync([id], cancellationToken);
        if (producto is null)
        {
            return NotFound();
        }

        producto.Activo = !producto.Activo;
        await context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> CodigoEnUsoAsync(string codigo, int? id, CancellationToken cancellationToken) =>
        context.Productos.AnyAsync(item =>
            item.ProductoId != id && item.Codigo == codigo, cancellationToken);

    private void ValidateAttributes(Producto producto)
    {
        if (!ProductAttributesValidator.TryValidate(producto.Atributos, out var error))
        {
            ModelState.AddModelError(nameof(producto.Atributos),
                error);
        }
    }
}

