namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// The two halves of the shared car controls. B03 assigns one role per
    /// connected player so steering and pedals can be tested online.
    /// </summary>
    public enum SharedCarRole : byte
    {
        None = 0,
        Steering = 1,
        Pedals = 2,
    }
}
