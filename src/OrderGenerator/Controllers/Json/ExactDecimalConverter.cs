using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrderGenerator.Controllers.Json;

/// <summary>
/// Reads a decimal only when the JSON number is represented exactly. The default reader rounds numbers
/// beyond decimal precision (e.g. 0.0099999999999999999999999999999 becomes 0.01), which could turn an
/// invalid value into a valid one before validation runs.
/// </summary>
public sealed class ExactDecimalConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number)
        {
            throw new JsonException();
        }

        var text = reader.HasValueSequence
            ? Encoding.UTF8.GetString(reader.ValueSequence)
            : Encoding.UTF8.GetString(reader.ValueSpan);

        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !IsSameNumber(text, value))
        {
            throw new JsonException();
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);

    private static bool IsSameNumber(string jsonNumber, decimal value) =>
        Canonical(jsonNumber) is { } canonical
        && canonical == Canonical(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Sign, significant digits and scale, without leading or trailing zeros. Null when the exponent is
    /// too large to be read: <see cref="decimal"/> still parses such a number when it rounds to zero.
    /// </summary>
    private static (bool Negative, string Digits, int Scale)? Canonical(string number)
    {
        var negative = number.StartsWith('-');
        var unsigned = negative ? number[1..] : number;

        var exponentIndex = unsigned.IndexOfAny(['e', 'E']);
        var exponent = 0;
        if (exponentIndex >= 0 && !int.TryParse(
            unsigned[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
        {
            return null;
        }

        var mantissa = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];

        var pointIndex = mantissa.IndexOf('.');
        var fraction = pointIndex < 0 ? string.Empty : mantissa[(pointIndex + 1)..];
        var digits = (pointIndex < 0 ? mantissa : mantissa[..pointIndex]) + fraction;
        var scale = fraction.Length - exponent;

        digits = digits.TrimStart('0');
        var trimmed = digits.TrimEnd('0');
        scale -= digits.Length - trimmed.Length;

        return trimmed.Length == 0 ? (false, "0", 0) : (negative, trimmed, scale);
    }
}
