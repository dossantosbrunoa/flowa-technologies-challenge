using System.Text.Json.Serialization;

namespace OrderAccumulator.Controllers.Contracts;

public enum OrderSortDirection
{
    [JsonStringEnumMemberName("desc")]
    Desc,

    [JsonStringEnumMemberName("asc")]
    Asc,
}
