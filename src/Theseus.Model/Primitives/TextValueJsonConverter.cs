using System.Text.Json;
using System.Text.Json.Serialization;

namespace Theseus.Model.Primitives;

/// <summary>
/// Writes a value object as the plain JSON string files held before it existed, as a value and as a dictionary key, so
/// adopting the type changes no file's format. Text that is not a valid value fails as a <see cref="JsonException"/>,
/// which every store already treats as an unreadable file.
/// </summary>
public abstract class TextValueJsonConverter<T> : JsonConverter<T>
    where T : class
{
    /// <inheritdoc />
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        FromText(reader.GetString());

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Text(value));

    /// <inheritdoc />
    public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        FromText(reader.GetString());

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WritePropertyName(Text(value));

    /// <summary>Makes the value from its stored text; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    protected abstract T Create(string text);

    /// <summary>The text the value is stored as.</summary>
    protected abstract string Text(T value);

    private T FromText(string? text)
    {
        if (text is null)
        {
            throw new JsonException($"A {typeof(T).Name} cannot be null.");
        }

        try
        {
            return Create(text);
        }
        catch (ArgumentException invalid)
        {
            throw new JsonException(invalid.Message, invalid);
        }
    }
}
