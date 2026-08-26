namespace Emberglide.Dragon
{
    /// <summary>
    /// What the dragon is doing on its feet (GDD 5.6). Exists ahead of the animator so the
    /// ground controller can be built and felt now, and the sourced model's ground animation
    /// set can be plugged straight onto these four names when it arrives.
    /// </summary>
    public enum GroundGait
    {
        Idle = 0,
        TurnInPlace = 1,
        Walk = 2,
        Run = 3
    }
}
