using Racing.Driving;
using Racing.Players;
using Unity.Cinemachine;
using UnityEngine;

namespace Racing.Cameras
{
    /// <summary>
    /// Places the Cinemachine camera it sits on. Chase view looks partly along the direction of
    /// travel rather than the nose, so a slide shows its angle; FOV grows with speed. Hood view
    /// is for sim players. Runs before the CinemachineBrain, which then renders the result.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class ChaseCamera : MonoBehaviour
    {
        public enum View
        {
            Chase,
            Hood,
        }

        public CarController target;
        public View view = View.Chase;

        [Header("Chase")]
        [Min(1f)] public float distance = 6.5f;
        [Min(0f)] public float height = 2.2f;
        [Tooltip("Height above the car's origin the camera aims at.")]
        public float lookHeight = 0.9f;
        [Tooltip("How far ahead of the car the camera aims.")]
        public float lookAhead = 2.5f;
        [Tooltip("0 follows the nose, 1 follows the direction of travel.")]
        [Range(0f, 1f)] public float velocityBlend = 0.5f;
        [Tooltip("Seconds for the camera to swing around behind the car.")]
        [Min(0.01f)] public float yawSmoothing = 0.3f;
        [Tooltip("Seconds to follow the car's height, to soak up bumps.")]
        [Min(0.01f)] public float heightSmoothing = 0.15f;

        [Header("Hood")]
        [Tooltip("Used only when the car has no HoodCamera child (CarModels places one over each body's hood).")]
        public Vector3 hoodOffset = new(0f, 0.55f, 0.3f);

        [Header("Field of view")]
        public float baseFov = 60f;
        public float maxFov = 74f;
        [Tooltip("Speed in km/h where the FOV reaches its maximum.")]
        [Min(1f)] public float maxFovSpeedKmh = 180f;

        CinemachineCamera cinemachineCamera;
        PlayerDriverInput viewInput;
        CarController viewInputOwner;
        Transform hoodMount;
        bool lookingBack;
        float yaw;
        float yawVelocity;
        float smoothedHeight;
        float heightVelocity;
        bool initialised;

        void Awake() => cinemachineCamera = GetComponent<CinemachineCamera>();

        /// <summary>Jump straight behind the target, no smoothing. Call after a respawn or a car swap.</summary>
        public void Snap() => initialised = false;

        void LateUpdate()
        {
            if (target == null)
                return;

            if (viewInputOwner != target)
            {
                viewInputOwner = target;
                viewInput = target.GetComponent<PlayerDriverInput>();
                hoodMount = target.transform.Find("HoodCamera");
            }

            if (viewInput != null && viewInput.ConsumeCameraPress())
                view = view == View.Chase ? View.Hood : View.Chase;

            bool lookBack = target.Commands.LookBack;
            Transform car = target.transform;

            // Pressing and releasing look-back both cut straight to the new view: swinging
            // around took a third of a second each way (15:42 playtest).
            if (lookBack != lookingBack)
            {
                lookingBack = lookBack;
                initialised = false;
            }

            // In hood view, looking back uses the chase view turned around: from the hood
            // the car's own roof would fill the screen.
            if (view == View.Hood && !lookBack)
            {
                Vector3 mount = hoodMount != null ? hoodMount.position : car.TransformPoint(hoodOffset);
                transform.SetPositionAndRotation(mount, car.rotation);
                SetFov(target.SpeedKmh);
                initialised = false;
                return;
            }

            Vector3 forward = Flat(car.forward);
            Vector3 velocity = Flat(target.Body.linearVelocity);
            float speed = velocity.magnitude;
            Vector3 heading = forward;
            if (speed > 3f && Vector3.Dot(velocity, forward) > 0f)
                heading = Vector3.Slerp(forward, velocity / speed, velocityBlend * Mathf.Clamp01((speed - 3f) / 7f));
            if (lookBack)
                heading = -heading;

            float targetYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
            Vector3 carPosition = car.position;

            if (!initialised)
            {
                yaw = targetYaw;
                yawVelocity = 0f;
                smoothedHeight = carPosition.y;
                heightVelocity = 0f;
                initialised = true;
            }

            yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, yawSmoothing);
            smoothedHeight = Mathf.SmoothDamp(smoothedHeight, carPosition.y, ref heightVelocity, heightSmoothing);

            Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 pivot = new(carPosition.x, smoothedHeight, carPosition.z);
            Vector3 position = pivot - direction * distance + Vector3.up * height;
            Vector3 aim = pivot + Vector3.up * lookHeight + direction * lookAhead;

            transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position, Vector3.up));
            SetFov(target.SpeedKmh);
        }

        void SetFov(float speedKmh)
        {
            float fov = Mathf.Lerp(baseFov, maxFov, speedKmh / maxFovSpeedKmh);
            if (cinemachineCamera != null)
            {
                var lens = cinemachineCamera.Lens;
                lens.FieldOfView = fov;
                cinemachineCamera.Lens = lens;
            }
            else if (TryGetComponent(out Camera plainCamera))
            {
                plainCamera.fieldOfView = fov;
            }
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
