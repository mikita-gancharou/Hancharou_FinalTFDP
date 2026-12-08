using Racing.Driving;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing.Players
{
    /// <summary>
    /// A human at the wheel: reads the Driving map of GameControls. With a <see cref="PlayerInput"/>
    /// on the same object it reads that player's own copy of the actions and devices (split
    /// screen); without one it reads the project-wide actions, so any device drives.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerDriverInput : MonoBehaviour, IDriverInput
    {
        InputAction throttle, brake, steer, handbrake, nitro, useItem, swapItem, lookBack, cameraView, respawn, pause;
        bool swapPressed, cameraPressed, respawnPerformed, pausePressed;
        InputActionMap map;

        /// <summary>The actions this player reads; a per-player copy limited to their devices in split screen.</summary>
        public InputActionAsset Actions { get; private set; }

        void OnEnable()
        {
            if (map != null)
            {
                map.Enable();
                return;
            }

            Bind(TryGetComponent(out PlayerInput player) && player.actions != null
                ? player.actions
                : InputSystem.actions);
        }

        // The project-wide map is shared, so only a player's own copy is switched off.
        void OnDisable()
        {
            if (Actions != InputSystem.actions)
                map?.Disable();
        }

        /// <summary>
        /// The button for an action on this player's devices, for on-screen hints: "E", "RB",
        /// or "E / RB" when the player may use either.
        /// </summary>
        public string ButtonFor(string actionName)
        {
            var action = map?.FindAction(actionName);
            if (action == null)
                return "";
            var devices = Actions.devices;
            bool keyboard = devices == null ? true : Has<Keyboard>(devices.Value);
            bool gamepad = devices == null ? Gamepad.all.Count > 0 : Has<Gamepad>(devices.Value);
            string key = keyboard ? Short(action.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard"))) : "";
            string pad = gamepad ? Short(action.GetBindingDisplayString(InputBinding.MaskByGroup("Gamepad"))) : "";
            return key != "" && pad != "" ? key + " / " + pad : key + pad;
        }

        static bool Has<T>(UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice> devices) where T : InputDevice
        {
            foreach (var device in devices)
                if (device is T)
                    return true;
            return false;
        }

        static string Short(string name) => name.Replace("Left Shift", "Shift").Replace("Escape", "Esc");

        /// <summary>Reads from these actions from now on.</summary>
        public void Bind(InputActionAsset actions)
        {
            if (actions == null)
                actions = InputSystem.actions;
            if (map != null && Actions != InputSystem.actions)
                map.Disable();

            Actions = actions;
            map = actions.FindActionMap("Driving", throwIfNotFound: true);
            throttle = map.FindAction("Throttle", true);
            brake = map.FindAction("Brake", true);
            steer = map.FindAction("Steer", true);
            handbrake = map.FindAction("Handbrake", true);
            nitro = map.FindAction("Nitro", true);
            useItem = map.FindAction("UseItem", true);
            swapItem = map.FindAction("SwapItem", true);
            lookBack = map.FindAction("LookBack", true);
            cameraView = map.FindAction("Camera", true);
            respawn = map.FindAction("Respawn", true);
            pause = map.FindAction("Pause", true);
            map.Enable();
        }

        // Presses are caught every frame and held until a physics step or the camera asks for
        // them, so a press is neither lost nor counted twice when frames and physics steps differ.
        void Update()
        {
            swapPressed |= swapItem.WasPressedThisFrame();
            cameraPressed |= cameraView.WasPressedThisFrame();
            respawnPerformed |= respawn.WasPerformedThisFrame();
            pausePressed |= pause.WasPressedThisFrame();
        }

        public DriverCommands Read()
        {
            var commands = new DriverCommands
            {
                Throttle = throttle.ReadValue<float>(),
                Brake = brake.ReadValue<float>(),
                Steer = steer.ReadValue<float>(),
                Handbrake = handbrake.IsPressed(),
                Nitro = nitro.IsPressed(),
                UseItemHeld = useItem.IsPressed(),
                SwapItemPressed = swapPressed,
                LookBack = lookBack.IsPressed(),
            };
            swapPressed = false;
            return commands;
        }

        /// <summary>True once per press of the camera button.</summary>
        public bool ConsumeCameraPress() => Consume(ref cameraPressed);

        /// <summary>True once per completed hold of the respawn button.</summary>
        public bool ConsumeRespawn() => Consume(ref respawnPerformed);

        /// <summary>True once per press of the pause button.</summary>
        public bool ConsumePause() => Consume(ref pausePressed);

        static bool Consume(ref bool flag)
        {
            bool value = flag;
            flag = false;
            return value;
        }
    }
}
