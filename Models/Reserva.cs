namespace MiPulperiaDeBarrio.Models;

public sealed class Reserva
{
    public long ReservaId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int ClienteId { get; set; }
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public string Estado { get; set; } = "RESERVADO";
    public DateTimeOffset CreadoEn { get; set; }
    public DateTimeOffset VenceEn { get; set; }
    public DateTimeOffset? FinalizadoEn { get; set; }
    public Cliente? Cliente { get; set; }
    public Sucursal? Sucursal { get; set; }
    public Producto? Producto { get; set; }
}
