namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// Temporary session team slot. B06 assigns players to Team1 or Team2 by
    /// join order; B07 spawns one car per team.
    /// </summary>
    public enum CarTeam : byte
    {
        None = 0,
        Team1 = 1,
        Team2 = 2,
    }
}
