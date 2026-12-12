using System.ComponentModel.DataAnnotations;
using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Tests;

public sealed class ModelValidationTests
{
    [Fact]
    public void ProductRejectsZeroReservationLimit()
    {
        var product = new Producto
        {
            Codigo = "SKU-1",
            Nombre = "Producto",
            Categoria = "General",
            Atributos = "{}",
            Precio = 1,
            MaxReservaUnidades = 0,
            MaxReservaHoras = 60
        };

        Assert.Contains(Validate(product), item => item.MemberNames.Contains(nameof(Producto.MaxReservaUnidades)));
    }

    [Fact]
    public void ReservationAndInventoryRequirePositiveQuantity()
    {
        var reservation = new ReservationCreateViewModel { Cantidad = 0 };
        var inventory = new InventoryCreateViewModel { Cantidad = 0 };

        Assert.Contains(Validate(reservation), item => item.MemberNames.Contains(nameof(reservation.Cantidad)));
        Assert.Contains(Validate(inventory), item => item.MemberNames.Contains(nameof(inventory.Cantidad)));
    }

    [Fact]
    public void ClientRequiresNameAndContactFields()
    {
        var client = new Cliente();

        var errors = Validate(client);

        Assert.Contains(errors, item => item.MemberNames.Contains(nameof(Cliente.Nombre)));
        Assert.Contains(errors, item => item.MemberNames.Contains(nameof(Cliente.Correo)));
    }

    private static List<ValidationResult> Validate(object model)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            errors,
            validateAllProperties: true);
        return errors;
    }
}


