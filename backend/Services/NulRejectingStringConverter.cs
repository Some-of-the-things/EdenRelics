using System.Text.Json;
using System.Text.Json.Serialization;

namespace Eden_Relics_BE.Services;

/// <summary>
/// Refuses text containing a NUL character in a request body. PostgreSQL text can't hold one, so
/// it would otherwise surface as a server error; as a JSON error it becomes a plain 400.
/// </summary>
public sealed class NulRejectingStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Expected text.");
        }
        return Check(reader.GetString());
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Check(reader.GetString())!;
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(value);
    }

    private static string? Check(string? value)
    {
        if (value is not null && value.Contains('\0'))
        {
            throw new JsonException("Text contains a character that isn't allowed.");
        }
        return value;
    }
}
