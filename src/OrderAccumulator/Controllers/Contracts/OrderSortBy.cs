using System.Text.Json.Serialization;

namespace OrderAccumulator.Controllers.Contracts;

public enum OrderSortBy
{
    [JsonStringEnumMemberName("processedAt")]
    ProcessedAt,

    [JsonStringEnumMemberName("quantity")]
    Quantity,

    [JsonStringEnumMemberName("price")]
    Price,

    [JsonStringEnumMemberName("totalValue")]
    TotalValue,
}
