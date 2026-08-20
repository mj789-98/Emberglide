namespace Emberglide.Dragon
{
    /// <summary>
    /// The four discrete growth stages (GDD 6.1). Gameplay stats are never lerped
    /// continuously with XP — they change only when the stage changes.
    /// </summary>
    public enum DragonStage
    {
        Hatchling = 0,
        Juvenile = 1,
        Adult = 2,
        Ancient = 3
    }
}
