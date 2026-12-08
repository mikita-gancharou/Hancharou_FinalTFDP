using UnityEngine;
using UnityEngine.Serialization;

namespace Racing.Data
{
    /// <summary>
    /// Driving help a player picks in the garage: Arcade, Sport or Sim. The front wheels always
    /// turn the way the stick points, and the aids only nudge the car while it is going wrong;
    /// see <see cref="Driving.DriverAids"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Assist Profile", fileName = "Assists")]
    public sealed class AssistProfile : ScriptableObject
    {
        public string displayName = "Sport";

        [Tooltip("Seconds to reach full lock from a digital input. 0 is instant. The stick returns to centre twice as fast.")]
        [Range(0f, 0.5f)] public float steeringSmoothing = 0.1f;

        [Tooltip("How far toward the turn full stick may steer at speed. 1 stops it where the front tyres grip best in a steady corner; 0 lets it go twice as far past that grip peak. Counter-steering always gets extra lock to catch a slide, and the wheels always turn the way the stick points.")]
        [FormerlySerializedAs("steeringAssist")]
        [Range(0f, 1f)] public float steeringLimit = 0.5f;

        [Tooltip("Slows a slide that keeps growing past 8 degrees, with a yaw push of at most 2.5 rad/s² at full strength. A slide that holds steady or shrinks is left alone, so it never straightens a drift.")]
        [Range(0f, 1f)] public float stabilityControl = 0.5f;

        [Tooltip("How little wheelspin the driven wheels may have: 1 holds them at peak grip, counting what cornering already asks of the tyre; lower lets more spin through; 0 is off. While the car slides and the driver counter-steers it steps back, since holding a drift needs wheelspin; with the stick centred or into the turn it keeps working and the rear grips again.")]
        [Range(0f, 1f)] public float tractionControl = 0.6f;

        [Tooltip("Anti-lock brakes: the brake pedal never locks a wheel, so the car steers while braking. The handbrake still locks.")]
        [Range(0f, 1f)] public float antiLockBrakes = 1f;

        [Header("Arcade layer")]
        [Tooltip("Multiplies every tyre's grip, and the steering lock that grip allows. 1 is the tyre model as tuned; arcade cars corner and brake harder than real ones.")]
        [Range(1f, 2f)] public float gripBoost = 1f;

        [Tooltip("Extra braking, in g, on top of what the tyres give, while the brake pedal is down and the wheels are on the ground. It pulls along the car's own axis, so it shortens the stop without straightening a slide.")]
        [Range(0f, 1f)] public float brakeAssist;

        [Tooltip("Turns the car at the yaw rate its front wheels ask for, within what the grip can hold, with a capped push. It turns the car in when the stick goes over and straightens it when the stick comes back, on any surface. Off while the handbrake is held, so the handbrake still throws the car into a slide.")]
        [Range(0f, 1f)] public float yawAssist;

        [Tooltip("In the air, brings the car level, nose along its flight, so it lands on its wheels. On one or two wheels it pushes the car back down before it tips over.")]
        [Range(0f, 1f)] public float airLeveling;
    }
}
