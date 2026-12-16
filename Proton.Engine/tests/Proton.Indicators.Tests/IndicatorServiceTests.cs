using Proton.Engine.Core.Models;

namespace Proton.Engine.Indicators.Tests;

public class IndicatorServiceTests
{
    private readonly IndicatorService _service = new();

    private static List<Bar> CreateBars(int count) =>
    [
        .. Enumerable.Range(0, count).Select(i => new Bar
        {
            Symbol = "TEST",
            Open = 100 + i,
            High = 101 + i,
            Low = 99 + i,
            Close = 100 + (i % 3 == 0 ? -i : i),
            Volume = 1_000,
            DateTimeUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i),
        })
    ];

    [Theory]
    [InlineData(IndicatorType.Rsi)]
    [InlineData(IndicatorType.Sma)]
    public void CalculateIndicator_WarmupBars_ReturnNull(IndicatorType type)
    {
        int window = _service.IndicatorWindowValues[type];
        List<Bar> bars = CreateBars(window + 10);

        List<decimal?> values = [.. _service.CalculateIndicator(type, bars)];

        Assert.Equal(bars.Count, values.Count);
        Assert.All(values.Take(window - 1), value => Assert.Null(value));
        Assert.All(values.Skip(window), value => Assert.NotNull(value));
    }

    [Fact]
    public void CalculateIndicator_Sma_MatchesArithmeticMean()
    {
        int window = _service.IndicatorWindowValues[IndicatorType.Sma];
        List<Bar> bars = CreateBars(window);

        decimal? last = _service.CalculateIndicator(IndicatorType.Sma, bars).Last();

        Assert.NotNull(last);
        Assert.Equal(bars.Average(x => x.Close), last.Value, precision: 6);
    }
}
