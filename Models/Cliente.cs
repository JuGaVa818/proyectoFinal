using System.ComponentModel.DataAnnotations;

namespace MiPulperiaDeBarrio.Models;

public sealed class Cliente
{
    public int ClienteId { get; set; }
    [Required, StringLength(80)] public string Nombre { get; set; } = string.Empty;
    [Required, StringLength(120)] public string Apellidos { get; set; } = string.Empty;
    [Required, StringLength(254), EmailAddress] public string Correo { get; set; } = string.Empty;
    [Required, StringLength(30), Phone] public string Telefono { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public DateTimeOffset CreadoEn { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
}
