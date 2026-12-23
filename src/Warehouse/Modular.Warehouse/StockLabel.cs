using System.Text.Json.Serialization;

namespace Modular.Warehouse;

[JsonConverter(typeof(JsonStringEnumConverter<StockLabel>))]
internal enum StockLabel
{
    InStock,
    FewLeft,
    OutOfStock
}

internal static class StockLabels
{
    private const uint FewLeftLimit = 5;

    internal static StockLabel For(uint available) => available switch
    {
        0 => StockLabel.OutOfStock,
        <= FewLeftLimit => StockLabel.FewLeft,
        _ => StockLabel.InStock
    };
}
