using System.ComponentModel.DataAnnotations;

namespace MiPulperiaDeBarrio.Models;

public sealed class InventoryCreateViewModel
{
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    [Range(1, int.MaxValue)]
    public int Cantidad { get; set; }
}

public sealed class ReservationCreateViewModel
{
    public int ClienteId { get; set; }
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    [Range(1, int.MaxValue)]
    public int Cantidad { get; set; }
}

public sealed class ProductBranchViewModel
{
    public int ProductoId { get; set; }
    public string Producto { get; set; } = string.Empty;
    public int SucursalId { get; set; }
    public string Sucursal { get; set; } = string.Empty;
    public int Disponible { get; set; }
    public int Reservada { get; set; }
    public bool CircuitBreakerOpen { get; set; }
}
