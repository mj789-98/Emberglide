namespace Emberglide.Core
{
    /// <summary>
    /// Elemental breath unlocks (GDD 5.5). Each one re-opens the whole island,
    /// which is why a 2 km island gets explored three times.
    ///
    /// Lives in Core rather than with the dragon because world objects need it too:
    /// a Burnable declares which element opens it, and Emberglide.World cannot
    /// reference Emberglide.Dragon (the dependency runs the other way).
    /// </summary>
    public enum BreathElement
    {
        Ember = 0,
        Frost = 1,
        Storm = 2
    }
}
