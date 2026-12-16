using Proton.Engine.Core.Models;

namespace Proton.Engine.Core.Interfaces;

public interface IIndicatorService
{
    Dictionary<IndicatorType, int> IndicatorWindowValues { get; }

    /// <summary>
    /// Calculates one value per bar. A value is <c>null</c> while the indicator is still warming up
    /// (not enough history yet); callers must treat it as "no value", never as zero.
    /// </summary>
    IEnumerable<decimal?> CalculateIndicator(IndicatorType type, IEnumerable<Bar> bars);
}
