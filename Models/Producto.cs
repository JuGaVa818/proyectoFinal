using System.ComponentModel.DataAnnotations;

namespace MiPulperiaDeBarrio.Models;

public sealed class Producto
{
    public int ProductoId { get; set; }
    [Required, StringLength(40)] [Display(Name = "Codigo")] public string Codigo { get; set; } = string.Empty;
    [Required, StringLength(160)] [Display(Name = "Nombre")] public string Nombre { get; set; } = string.Empty;
    [StringLength(500)] [Display(Name = "Descripcion")] public string Descripcion { get; set; } = string.Empty;
    [Required, StringLength(80)] [Display(Name = "Categoria")] public string Categoria { get; set; } = string.Empty;
    [Required] [Display(Name = "Atributos (JSON)")] public string Atributos { get; set; } = "{}";
    [Range(typeof(decimal), "0.01", "9999999999.99", ParseLimitsInInvariantCulture = true)] public decimal Precio { get; set; }
    [Range(1, int.MaxValue)] [Display(Name = "Maximo de unidades por reserva")] public int MaxReservaUnidades { get; set; } = 1;
    [Range(1, int.MaxValue)] [Display(Name = "Maximo de horas por reserva")] public int MaxReservaHoras { get; set; } = 24;
    [Range(0, int.MaxValue)] [Display(Name = "Existencia minima")] public int ExistenciaMinima { get; set; }
    [Display(Name = "Activo")] public bool Activo { get; set; } = true;
    public DateTimeOffset CreadoEn { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
}
