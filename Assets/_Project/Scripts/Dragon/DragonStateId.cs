namespace Emberglide.Dragon
{
    /// <summary>
    /// The dragon is always in exactly one of these (GDD 5.1). Flight is a state
    /// machine, not a pile of booleans.
    /// </summary>
    public enum DragonStateId
    {
        Glide = 0,
        Flap = 1,
        Dive = 2,
        Soar = 3,
        Perched = 4,
        Ground = 5,
        Stunned = 6
    }
}
