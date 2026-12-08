using Racing.Driving;

namespace Racing.Race
{
    /// <summary>
    /// Sits between a driver and the car and applies the race: held on the grid, coasting while
    /// wrecked, and an autopilot once a player has finished.
    /// </summary>
    public sealed class RaceDriver : IDriverInput
    {
        readonly RaceCar owner;

        public IDriverInput Source { get; }
        public IDriverInput Autopilot { get; }

        /// <summary>The throttle the driver held on the last read, for launch timing on the grid.</summary>
        public float RawThrottle { get; private set; }

        public RaceDriver(RaceCar owner, IDriverInput source, IDriverInput autopilot)
        {
            this.owner = owner;
            Source = source;
            Autopilot = autopilot;
        }

        public DriverCommands Read()
        {
            var commands = Source != null ? Source.Read() : default;
            RawThrottle = commands.Throttle;

            if (owner.Frozen)
                return new DriverCommands { Brake = 1f, Handbrake = true, LookBack = commands.LookBack };

            if (owner.Damage != null && owner.Damage.Wrecked)
                return new DriverCommands { Brake = 0.3f };

            if (owner.Finished && Autopilot != null)
            {
                var auto = Autopilot.Read();
                auto.UseItemHeld = false;
                auto.Nitro = false;
                auto.LookBack = commands.LookBack;
                return auto;
            }

            return commands;
        }
    }
}
