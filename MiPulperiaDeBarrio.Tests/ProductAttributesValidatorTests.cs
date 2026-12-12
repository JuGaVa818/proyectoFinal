using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Tests;

public sealed class ProductAttributesValidatorTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"color\":\"azul\",\"talla\":30}")]
    public void AcceptsJsonObjects(string attributes)
    {
        Assert.True(ProductAttributesValidator.TryValidate(attributes, out var error));
        Assert.Empty(error);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"valor\"")]
    [InlineData("null")]
    public void RejectsValidJsonThatIsNotAnObject(string attributes)
    {
        Assert.False(ProductAttributesValidator.TryValidate(attributes, out var error));
        Assert.Contains("objeto JSON", error);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("")]
    public void RejectsMalformedJson(string attributes)
    {
        Assert.False(ProductAttributesValidator.TryValidate(attributes, out var error));
        Assert.Contains("JSON válido", error);
    }
}
