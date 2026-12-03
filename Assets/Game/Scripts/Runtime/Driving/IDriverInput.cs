namespace Racing.Driving
{
    /// <summary>What a driver asks the car to do this frame. Analog values are 0..1, steer is -1..1.</summary>
    public struct DriverCommands
    {
        public float Throttle;
        public float Brake;
        public float Steer;
        public bool Handbrake;
        public bool Nitro;
        public bool UseItemHeld;
        public bool SwapItemPressed;
        public bool LookBack;
    }

    /// <summary>
    /// The only way anything drives a car. Players (keyboard, gamepad) and AI implement it;
    /// the car controller never knows which one is at the wheel.
    /// </summary>
    public interface IDriverInput
    {
        DriverCommands Read();
    }
}
