using System.ComponentModel.DataAnnotations;

namespace MiPulperiaDeBarrio.Models;

public sealed class Sucursal
{
    public int SucursalId { get; set; }
    [Required, StringLength(120)] public string Nombre { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Provincia { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Canton { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Distrito { get; set; } = string.Empty;
    [Required, StringLength(250)] public string Direccion { get; set; } = string.Empty;
    [Required, StringLength(30), Phone] public string Telefono { get; set; } = string.Empty;
    [StringLength(254), EmailAddress] public string? Correo { get; set; }
    public bool Activa { get; set; } = true;
    public DateTimeOffset CreadoEn { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
}
