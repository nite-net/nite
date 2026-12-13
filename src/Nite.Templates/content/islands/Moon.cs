namespace NITE_NAMESPACE;

/// <summary>The moon on one day: what /api/moon returns.</summary>
/// <param name="Cycle">Position in the cycle: 0 is new, 0.5 is full.</param>
/// <param name="Illumination">The lit fraction of the disc, 0 to 1.</param>
/// <param name="Age">Days since the new moon.</param>
public sealed record MoonInfo(DateOnly Date, string Phase, double Cycle, double Illumination, double Age, DateOnly NextFull);

/// <summary>The moon's phase from the mean length of a lunar month. Good to about a day.</summary>
public static class MoonPhase
{
    private const double Synodic = 29.530588853; // days between new moons
    private static readonly DateTime KnownNewMoon = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    public static MoonInfo On(DateOnly day)
    {
        var noon = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
        var age = (noon - KnownNewMoon).TotalDays % Synodic;
        if (age < 0)
        {
            age += Synodic;
        }

        var cycle = age / Synodic;
        var phase = cycle switch
        {
            < 0.03 or >= 0.97 => "New moon",
            < 0.22 => "Waxing crescent",
            < 0.28 => "First quarter",
            < 0.47 => "Waxing gibbous",
            < 0.53 => "Full moon",
            < 0.72 => "Waning gibbous",
            < 0.78 => "Last quarter",
            _ => "Waning crescent",
        };
        var daysToFull = (Synodic / 2 - age + Synodic) % Synodic;

        return new MoonInfo(
            day,
            phase,
            cycle,
            Illumination: (1 - Math.Cos(2 * Math.PI * cycle)) / 2,
            age,
            NextFull: day.AddDays((int)Math.Round(daysToFull)));
    }
}
