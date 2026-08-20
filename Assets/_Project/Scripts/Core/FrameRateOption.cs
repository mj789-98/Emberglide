namespace Emberglide.Core
{
    /// <summary>
    /// Selectable frame rates. Per GDD 4.1 the hard requirement is stability at the
    /// chosen rate, not the number itself — sustained 60 is what causes thermal throttle
    /// on mid-range hardware, so the player gets to choose.
    /// </summary>
    public enum FrameRateOption
    {
        Thirty = 30,
        Sixty = 60
    }
}
