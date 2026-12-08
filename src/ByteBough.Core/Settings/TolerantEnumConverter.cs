using System.Text.Json;
using System.Text.Json.Serialization;

namespace ByteBough.Core.Settings;

/// <summary>
/// Writes a choice as its name ("Light") and reads it back by name, ignoring case. A name this version doesn't know
/// (a newer version's choice, or a typo) gives the first choice instead of making the whole file unreadable.
/// </summary>
internal sealed class TolerantEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(TolerantEnumConverter<>).MakeGenericType(typeToConvert))!;

    private sealed class TolerantEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String
                && Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var value)
                && Enum.IsDefined(value))
            {
                return value;
            }

            // A number, list or object where a word belongs: step over all of it so the rest of the file still reads.
            _ = reader.TrySkip();
            return default;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }
}
