using System.Text.Json;

namespace MiPulperiaDeBarrio.Models;

public static class ProductAttributesValidator
{
    public static bool TryValidate(string? attributes, out string error)
    {
        try
        {
            using var json = JsonDocument.Parse(attributes ?? string.Empty);
            if (json.RootElement.ValueKind == JsonValueKind.Object)
            {
                error = string.Empty;
                return true;
            }

            error = "Los atributos deben ser un objeto JSON.";
            return false;
        }
        catch (JsonException)
        {
            error = "Los atributos deben contener JSON válido.";
            return false;
        }
    }
}
