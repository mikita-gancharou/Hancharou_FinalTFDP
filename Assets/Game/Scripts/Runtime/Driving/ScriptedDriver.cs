namespace Racing.Driving
{
    /// <summary>A driver whose commands code sets directly: tests, the handling bench, demos.</summary>
    public sealed class ScriptedDriver : IDriverInput
    {
        public DriverCommands Commands;

        public DriverCommands Read() => Commands;
    }
}
