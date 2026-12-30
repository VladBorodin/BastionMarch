using System;

namespace BastionMarch.Simulation.Combat
{
    public enum RangeWeather { Calm, EastWind, WestWind, Rain }

    public static class GunneryWeather
    {
        // Wind names describe the direction of drift in world space.
        public static decimal Acceleration(RangeWeather weather) => weather switch
        {
            RangeWeather.Calm or RangeWeather.Rain => 0,
            RangeWeather.EastWind => .35m,
            RangeWeather.WestWind => -.35m,
            _ => throw new ArgumentOutOfRangeException(nameof(weather))
        };

        public static decimal Dispersion(RangeWeather weather) => weather switch
        {
            RangeWeather.Calm => 1,
            RangeWeather.EastWind or RangeWeather.WestWind => 1.25m,
            RangeWeather.Rain => 1.75m,
            _ => throw new ArgumentOutOfRangeException(nameof(weather))
        };

        public static decimal Sight(RangeWeather weather) => weather switch
        {
            RangeWeather.Calm or RangeWeather.EastWind or RangeWeather.WestWind => 130,
            RangeWeather.Rain => 95,
            _ => throw new ArgumentOutOfRangeException(nameof(weather))
        };
    }
}
