namespace MiPulperiaDeBarrio.Models;

public sealed class InventarioSucursal
{
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    public int CantidadDisponible { get; set; }
    public int CantidadReservada { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
    public Sucursal? Sucursal { get; set; }
    public Producto? Producto { get; set; }
}
