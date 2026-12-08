using Racing.Cameras;
using Racing.Data;
using Racing.Driving;
using Racing.Players;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing.Lab
{
    /// <summary>
    /// The CarLab test ground: spawns one car for the player, swaps chassis and assist
    /// profiles, puts the car back on its wheels. Lab-only shortcuts read devices directly;
    /// driving itself goes through the normal controls.
    /// </summary>
    public sealed class CarLab : MonoBehaviour
    {
        public CarController[] carPrefabs;
        public AssistProfile[] assistProfiles;
        [Tooltip("Index into Assist Profiles used at start.")]
        public int startAssists = 1;
        public Transform spawnPoint;
        public ChaseCamera chaseCamera;
        public CarDebugHud hud;

        int carIndex;
        int assistIndex;

        public CarController Car { get; private set; }

        public string HelpText =>
            "Drive: W/S or triggers · steer A/D or stick · handbrake Space / A · camera V / Y · look back C / right stick down\n" +
            "Car: 1 2 3 or d-pad left/right · assists: Tab or d-pad up/down · recover: hold R / View · back to start: Backspace · telemetry: F1";

        void Start()
        {
            assistIndex = Mathf.Clamp(startAssists, 0, Mathf.Max(0, assistProfiles.Length - 1));
            Spawn(0, spawnPoint.position, spawnPoint.rotation);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                for (int i = 0; i < carPrefabs.Length && i < 9; i++)
                {
                    if (keyboard[Key.Digit1 + i].wasPressedThisFrame)
                        SwapCar(i);
                }

                if (keyboard.tabKey.wasPressedThisFrame)
                    CycleAssists(1);
                if (keyboard.backspaceKey.wasPressedThisFrame)
                    BackToStart();
                if (keyboard.f1Key.wasPressedThisFrame && hud != null)
                    hud.enabled = !hud.enabled;
            }

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.dpad.right.wasPressedThisFrame)
                    SwapCar((carIndex + 1) % carPrefabs.Length);
                if (gamepad.dpad.left.wasPressedThisFrame)
                    SwapCar((carIndex + carPrefabs.Length - 1) % carPrefabs.Length);
                if (gamepad.dpad.up.wasPressedThisFrame)
                    CycleAssists(1);
                if (gamepad.dpad.down.wasPressedThisFrame)
                    CycleAssists(-1);
            }

            if (Car != null && Car.TryGetComponent(out PlayerDriverInput input) && input.ConsumeRespawn())
                Recover();
        }

        void SwapCar(int index)
        {
            if (Car == null)
                return;

            Vector3 position = Car.transform.position + Vector3.up * 0.5f;
            Quaternion rotation = Upright(Car.transform.forward);
            Destroy(Car.gameObject);
            Spawn(index, position, rotation);
        }

        void Spawn(int index, Vector3 position, Quaternion rotation)
        {
            carIndex = index;
            Car = Instantiate(carPrefabs[index], position, rotation);
            Car.name = carPrefabs[index].name;
            Car.Driver = Car.gameObject.AddComponent<PlayerDriverInput>();
            Car.assists = assistProfiles.Length > 0 ? assistProfiles[assistIndex] : null;

            if (chaseCamera != null)
            {
                chaseCamera.target = Car;
                chaseCamera.Snap();
            }

            if (hud != null)
                hud.target = Car;
        }

        void CycleAssists(int step)
        {
            if (assistProfiles.Length == 0)
                return;
            assistIndex = (assistIndex + step + assistProfiles.Length) % assistProfiles.Length;
            if (Car != null)
                Car.assists = assistProfiles[assistIndex];
        }

        void Recover()
        {
            Car.ResetTo(Car.transform.position + Vector3.up * 1.5f, Upright(Car.transform.forward));
            if (chaseCamera != null)
                chaseCamera.Snap();
        }

        void BackToStart()
        {
            Car.ResetTo(spawnPoint.position, spawnPoint.rotation);
            if (chaseCamera != null)
                chaseCamera.Snap();
        }

        static Quaternion Upright(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward) : Quaternion.identity;
        }
    }
}
