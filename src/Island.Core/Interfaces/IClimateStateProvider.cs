using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Optional provider exposing live local weather and latitude metadata for climate-adaptive community themes.
/// </summary>
public interface IClimateStateProvider
{
    ThemeClimateContext GetCurrentClimate(double? fallbackLatitude = null);
    event EventHandler? ClimateChanged;
}
