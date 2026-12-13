namespace Nite.Tests;

/// <summary>The moon maths the starter templates ship (src/Nite.Templates/content/*/Moon.cs).</summary>
public class MoonPhaseTests
{
    [Theory]
    [InlineData(2026, 12, 9, "New moon")]
    [InlineData(2026, 12, 13, "Waxing crescent")]
    [InlineData(2026, 12, 24, "Full moon")]
    [InlineData(2026, 12, 29, "Waning gibbous")]
    public void Phases_match_the_sky_within_a_day(int year, int month, int day, string phase)
    {
        Assert.Equal(phase, NITE_NAMESPACE.MoonPhase.On(new DateOnly(year, month, day)).Phase);
    }

    [Fact]
    public void Illumination_runs_from_new_to_full()
    {
        var newMoon = NITE_NAMESPACE.MoonPhase.On(new DateOnly(2026, 12, 9));
        var full = NITE_NAMESPACE.MoonPhase.On(new DateOnly(2026, 12, 24));
        var crescent = NITE_NAMESPACE.MoonPhase.On(new DateOnly(2026, 12, 13));

        Assert.InRange(newMoon.Illumination, 0, 0.01);
        Assert.InRange(full.Illumination, 0.99, 1);
        Assert.InRange(crescent.Illumination, 0.15, 0.2);
        Assert.InRange(crescent.Age, 4.0, 4.2);
    }

    [Fact]
    public void The_next_full_moon_is_ahead_and_less_than_a_month_away()
    {
        for (var day = new DateOnly(2026, 1, 1); day < new DateOnly(2027, 1, 1); day = day.AddDays(1))
        {
            var moon = NITE_NAMESPACE.MoonPhase.On(day);
            Assert.InRange(moon.NextFull.DayNumber - day.DayNumber, 0, 30);
            Assert.InRange(moon.Cycle, 0, 1);
        }
    }

    [Fact]
    public void Dates_before_the_reference_new_moon_work()
    {
        var moon = NITE_NAMESPACE.MoonPhase.On(new DateOnly(1969, 7, 20));

        Assert.InRange(moon.Age, 0, 29.54);
        Assert.Equal("Waxing crescent", moon.Phase);
    }
}
