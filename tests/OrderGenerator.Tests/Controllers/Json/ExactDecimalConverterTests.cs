using System.Globalization;
using System.Text.Json;
using OrderGenerator.Controllers.Json;

namespace OrderGenerator.Tests.Controllers.Json;

public class ExactDecimalConverterTests
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    [Theory]
    [InlineData("35.50", "35.50")]
    [InlineData("35.5000000000000000000000000000", "35.5")]
    [InlineData("0.01", "0.01")]
    [InlineData("1e2", "100")]
    [InlineData("1E2", "100")]
    [InlineData("3550e-2", "35.5")]
    [InlineData("-12.34", "-12.34")]
    [InlineData("0", "0")]
    [InlineData("-0.00", "0")]
    [InlineData("79228162514264337593543950335", "79228162514264337593543950335")]
    public void GivenExactlyRepresentableNumber_WhenReading_ThenReturnsSameValue(string json, string expected)
    {
        var value = JsonSerializer.Deserialize<decimal>(json, Options);

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData("0.0099999999999999999999999999999")]
    [InlineData("999.99000000000000000000000000001")]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("79228162514264337593543950336")]
    [InlineData("1e400")]
    [InlineData("1e-99999999999")]
    [InlineData("0e99999999999")]
    [InlineData("\"35.50\"")]
    [InlineData("true")]
    public void GivenNumberNotExactlyRepresentableOrNotANumber_WhenReading_ThenThrows(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<decimal>(json, Options));
    }

    [Fact]
    public void GivenDecimal_WhenWriting_ThenWritesJsonNumber()
    {
        Assert.Equal("35.50", JsonSerializer.Serialize(35.50m, Options));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        ApiJsonSerializerOptions.Apply(options);
        return options;
    }
}
