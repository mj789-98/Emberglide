namespace Emberglide.Core
{
    /// <summary>
    /// User-facing quality levels. Per GDD 4.1 this drives, in order of impact:
    /// fog distance, shadow distance, LOD bias, texture mip limit, particle budget, MSAA.
    /// </summary>
    public enum QualityTier
    {
        Low = 0,
        Medium = 1,
        High = 2
    }
}
