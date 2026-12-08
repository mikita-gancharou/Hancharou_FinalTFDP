using System.Collections.Generic;
using Racing.Combat;
using Racing.Driving;
using Racing.Race;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing.UI
{
    /// <summary>
    /// Title, main menu, join, garage, race setup, settings and credits (GDD §14.1). Everything
    /// works from keyboard, gamepad and mouse; in the garage each player drives their own panel
    /// with their own device (the mouse belongs to the keyboard player), and their car turns on
    /// the floor behind it. Every screen shares one layout: the title bar and dark boxes with
    /// their content left-aligned. A hint line at the bottom only where the screen needs one:
    /// joining, and readying up with two players.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        public RaceAssets assets;
        public Transform[] pedestals;
        public string raceScene = "Junction";

        const string CreditsText =
            "Made by Mikita Hancharou.\n\n" +
            "Cars, track props and fonts: Kenney (www.kenney.nl), CC0.\n" +
            "Engine: Unity 6.";

        enum Screen
        {
            Title,
            Main,
            Join,
            Garage,
            Setup,
            Settings,
            Credits,
        }

        sealed class Seat
        {
            public PlayerSlot slot;
            public InputActionAsset actions;
            public MenuInput input;
            public MenuList list;
            public Text stats;
            public Image[] bars;
            public bool ready;
            public GameObject preview;
            public Text status;
        }

        Screen screen;
        Canvas canvas;
        RectTransform page;
        MenuInput anyInput;
        MenuList menu;
        readonly List<Seat> seats = new();
        float titleBlink;
        Text titlePrompt;
        bool anyPressed;
        int shownFrame;
        float shownTime;

        /// <summary>Index of the Ready button in a garage panel: Car, Paint, Ready.</summary>
        const int ReadyItem = 2;

        // Layout shared by every screen, in reference pixels (1280 x 720).
        const float BoxTop = -128f;
        const float BoxWidth = 560f;
        const float SideX = 330f;
        const float Margin = 24f;
        const int ItemSize = 24;
        const float ItemSpacing = 44f;

        const string BackKeys = "Esc / B / right click: back";

        static readonly string[] StatNames = { "SPEED", "ACCELERATION", "WEIGHT", "HANDLING" };

        static readonly string[,] Controls =
        {
            { "Throttle", "W", "RT" },
            { "Brake / reverse", "S", "LT" },
            { "Steer", "A  D", "Left stick" },
            { "Handbrake", "Space", "A" },
            { "Nitro", "Shift", "B" },
            { "Use item", "E", "RB" },
            { "Swap item", "Q", "LB" },
            { "Look back", "C", "Right stick down" },
            { "Camera", "V", "Y" },
            { "Respawn", "Hold R", "Hold View" },
            { "Pause", "Esc", "Start" },
        };

        const string DifficultyKey = "AiDifficulty", LapsKey = "Laps", VolumeKey = "MasterVolume";
        static bool prefsLoaded;

        /// <summary>
        /// The last difficulty, lap count and volume chosen, once per launch. Not in RaceSetup's
        /// defaults, so tests that start the race scene directly keep Normal. The 15:42 playtest
        /// ran on Normal because each launch began there again.
        /// </summary>
        static void LoadPrefs()
        {
            if (prefsLoaded)
                return;
            prefsLoaded = true;
            RaceSetup.Difficulty = Mathf.Clamp(PlayerPrefs.GetInt(DifficultyKey, RaceSetup.Difficulty), 0, 2);
            RaceSetup.Laps = Mathf.Clamp(PlayerPrefs.GetInt(LapsKey, RaceSetup.Laps), 1, 5);
            RaceSetup.MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, RaceSetup.MasterVolume));
        }

        static void SavePref(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }

        void Start()
        {
            LoadPrefs();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            AudioListener.volume = RaceSetup.MasterVolume;
            Audio.MenuSound.Configure(assets);
            canvas = UIKit.Canvas("Menu");
            anyInput = new MenuInput(InputSystem.actions);
            InputSystem.actions.FindActionMap("Driving")?.Disable();
            MenuCursor.Keep();

            if (RaceSetup.BackToGarage && RaceSetup.Players.Count > 0)
            {
                RaceSetup.BackToGarage = false;
                foreach (var slot in RaceSetup.Players)
                    AddSeat(slot);
                Show(Screen.Garage);
            }
            else
            {
                Show(Screen.Title);
            }
        }

        void OnDestroy()
        {
            ClearSeats();
            InputSystem.actions.FindActionMap("Driving")?.Enable();
        }

        void Show(Screen next)
        {
            Playtest.Telemetry.Event("menu", ("screen", next.ToString()));
            screen = next;
            shownFrame = Time.frameCount;
            shownTime = Time.unscaledTime;
            if (page != null)
                Destroy(page.gameObject);
            page = UIKit.Stretch("Page", canvas.transform);
            menu = null;

            switch (next)
            {
                case Screen.Title: BuildTitle(); break;
                case Screen.Main: BuildMain(); break;
                case Screen.Join: BuildJoin(); break;
                case Screen.Garage: BuildGarage(); break;
                case Screen.Setup: BuildSetup(); break;
                case Screen.Settings: BuildSettings(); break;
                case Screen.Credits: BuildCredits(); break;
            }

            UpdatePreviews();
        }

        // ---------------------------------------------------------------- layout

        /// <summary>The title bar across the top.</summary>
        Text Heading(string text, float y = -30f, int size = 48)
        {
            UIKit.Panel("Band", page, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y + 8f), new Vector2(2400f, size + 34f), UIKit.Band);
            return UIKit.Label("Heading", page, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(1240f, size + 20f), text, size, TextAnchor.MiddleCenter, Color.white, true);
        }

        /// <summary>A dark box hanging under the title bar, centred at <paramref name="x"/>.</summary>
        RectTransform Box(string name, float x, float width, float height) =>
            (RectTransform)UIKit.Panel(name, page, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, BoxTop), new Vector2(width, height), UIKit.Band).transform;

        /// <summary>An accent caption in a box's top-left corner.</summary>
        static Text Caption(RectTransform box, string text) =>
            UIKit.Label("Caption", box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, -14f), new Vector2(box.sizeDelta.x - 2f * Margin, 34f), text, 24, TextAnchor.MiddleLeft, UIKit.Accent, true);

        /// <summary>Thin text in a box, left-aligned and wrapped at the box's inner width.</summary>
        static Text Body(RectTransform box, string name, float y, float height, string text, int size, Color color)
        {
            var label = UIKit.Label(name, box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, y), new Vector2(box.sizeDelta.x - 2f * Margin, height), text, size, TextAnchor.UpperLeft, color);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            return label;
        }

        /// <summary>A menu across a box's inner width, rows left-aligned, starting <paramref name="y"/> below its top.</summary>
        static MenuList BoxMenu(RectTransform box, float y, float valueColumn = 0.5f, int size = ItemSize, float spacing = ItemSpacing) =>
            new(box, new Vector2(0.5f, 1f), new Vector2(0f, y), box.sizeDelta.x - 2f * Margin, size, spacing) { valueColumn = valueColumn };

        /// <summary>The hint line at the bottom, on the screens that need one.</summary>
        void Hint(string text) =>
            UIKit.Label("Hint", page, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(1240f, 26f), text, 16, TextAnchor.MiddleCenter, UIKit.Dim);

        // ---------------------------------------------------------------- screens

        void BuildTitle()
        {
            Heading("SCRAPYARD RALLYCROSS", -170f, 64);
            UIKit.Label("Sub", page, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -280f), new Vector2(1000f, 40f), "LIVE FROM JUNCTION", 26, TextAnchor.MiddleCenter, UIKit.Accent, true);
            titlePrompt = UIKit.Label("Press", page, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(800f, 40f), "PRESS ANY BUTTON", 30, TextAnchor.MiddleCenter, Color.white, true);
            anyPressed = false;
            InputSystem.onAnyButtonPress.CallOnce(_ => anyPressed = true);
        }

        void BuildMain()
        {
            Heading("SCRAPYARD RALLYCROSS");
            bool quit = Application.platform != RuntimePlatform.WebGLPlayer;
            const float spacing = 54f;
            var box = Box("Main", 0f, 420f, 2f * Margin + (quit ? 4 : 3) * spacing);
            menu = BoxMenu(box, -Margin, 0.5f, 30, spacing);
            menu.Button("Race", () => Show(Screen.Join));
            menu.Button("Settings", () => Show(Screen.Settings));
            menu.Button("Credits", () => Show(Screen.Credits));
            if (quit)
                menu.Button("Quit", Application.Quit);
        }

        void BuildJoin()
        {
            Heading("JOIN");
            ClearSeats();
            for (int i = 0; i < 2; i++)
            {
                var box = Box("Seat" + i, i == 0 ? -SideX : SideX, BoxWidth, 110f);
                Caption(box, "PLAYER " + (i + 1));
                seatStatus[i] = Body(box, "Status", -60f, 30f, "", 16, UIKit.Dim);
            }

            Hint("Enter / A / click on your own device: join     Player 1 again: continue     " + BackKeys);
        }

        readonly Text[] seatStatus = new Text[2];

        void BuildGarage()
        {
            Heading("GARAGE");
            for (int i = 0; i < seats.Count; i++)
                BuildSeatPanel(seats[i], i, seats.Count);
            if (seats.Count > 1)
                Hint("Each player readies up on their own device");
        }

        void BuildSeatPanel(Seat seat, int index, int count)
        {
            float x = count == 1 || index == 0 ? -SideX : SideX;
            var panel = Box("Panel" + index, x, BoxWidth, 456f);
            Caption(panel, "PLAYER " + (index + 1));
            UIKit.Label("Device", panel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-Margin, -14f), new Vector2(300f, 34f),
                DeviceName(seat.slot), 15, TextAnchor.MiddleRight, UIKit.Dim);

            const float listTop = -60f;
            seat.list = BoxMenu(panel, listTop, 0.42f);
            seat.list.Option("Car", ChassisNames(), seat.slot.chassis, v => { seat.slot.chassis = v; Changed(seat); });
            seat.list.Option("Paint", assets.playerColorNames, seat.slot.color, v => { seat.slot.color = v; Changed(seat); });
            seat.list.Button("Ready", () => { seat.ready = !seat.ready; Changed(seat); });

            float y = listTop - 3f * ItemSpacing - 6f;
            seat.status = UIKit.Label("Ready", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, y), new Vector2(300f, 30f), "", 22, TextAnchor.MiddleLeft, Color.green, true);

            y -= 46f;
            seat.bars = new Image[StatNames.Length];
            for (int s = 0; s < StatNames.Length; s++)
            {
                UIKit.Label(StatNames[s], panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Margin, y - s * 30f), new Vector2(190f, 24f), StatNames[s], 15, TextAnchor.MiddleLeft, UIKit.Dim, true);
                UIKit.Bar("Bar" + s, panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(220f, y - s * 30f - 5f), new Vector2(BoxWidth - 220f - Margin, 14f), UIKit.Accent, out seat.bars[s]);
            }

            y -= StatNames.Length * 30f + 14f;
            seat.stats = Body(panel, "Blurb", y, 60f, "", 15, Color.white);
            Changed(seat);
        }

        void Changed(Seat seat)
        {
            var entry = assets.chassis[Mathf.Clamp(seat.slot.chassis, 0, assets.chassis.Length - 1)];
            float mass = entry.prefab != null && entry.prefab.stats != null ? entry.prefab.stats.mass : 1200f;
            float[] values = { entry.speed, entry.acceleration, Mathf.InverseLerp(900f, 2400f, mass), entry.handling };
            for (int s = 0; s < values.Length && seat.bars != null; s++)
                UIKit.SetBar(seat.bars[s], Mathf.Clamp(values[s], 0.05f, 1f));
            if (seat.stats != null)
                seat.stats.text = entry.blurb;
            if (seat.status != null)
                seat.status.text = seat.ready ? "READY" : "";
            if (seat.list != null && seat.list.Items.Count > ReadyItem)
            {
                seat.list.Items[ReadyItem].label = seat.ready ? "Not ready" : "Ready";
                seat.list.Refresh();
            }

            UpdatePreviews();
        }

        void BuildSetup()
        {
            Heading("RACE SETUP");
            const float listTop = -60f;
            const int rows = 4;
            var box = Box("Setup", -SideX, BoxWidth, -listTop + rows * ItemSpacing + 120f);
            Caption(box, "JUNCTION");
            menu = BoxMenu(box, listTop);
            menu.Option("Laps", new[] { "1", "2", "3", "4", "5" }, RaceSetup.Laps - 1, v =>
            {
                RaceSetup.Laps = v + 1;
                SavePref(LapsKey, RaceSetup.Laps);
            });
            menu.Option("AI difficulty", new[] { "Easy", "Normal", "Hard" }, RaceSetup.Difficulty, v =>
            {
                RaceSetup.Difficulty = v;
                SavePref(DifficultyKey, v);
            });
            menu.Button("START RACE", StartRace);
            menu.Button("Back", () => Show(Screen.Garage));
            Body(box, "Track", listTop - rows * ItemSpacing - 14f, 100f,
                $"Rail yard and quarry, a figure eight on two levels. {RaceSetup.AiCars} AI drivers on the grid. " +
                "Joker once per race (+5 s if skipped). Mind the train.", 15, UIKit.Dim);
        }

        void BuildSettings()
        {
            Heading("SETTINGS");
            const float listTop = -60f;
            var options = Box("Options", -SideX, BoxWidth, -listTop + 4 * ItemSpacing + Margin);
            Caption(options, "OPTIONS");
            menu = BoxMenu(options, listTop);
            var volumes = new[] { "0%", "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%" };
            menu.Option("Volume", volumes, Mathf.RoundToInt(RaceSetup.MasterVolume * 10f), v =>
            {
                RaceSetup.MasterVolume = v / 10f;
                AudioListener.volume = RaceSetup.MasterVolume;
                PlayerPrefs.SetFloat(VolumeKey, RaceSetup.MasterVolume);
                PlayerPrefs.Save();
            });
            menu.Option("Split screen", new[] { "Horizontal", "Vertical" }, RaceSetup.VerticalSplit ? 1 : 0, v => RaceSetup.VerticalSplit = v == 1);
            menu.Option("Quality", QualitySettings.names, QualitySettings.GetQualityLevel(), v => QualitySettings.SetQualityLevel(v, true));
            menu.Button("Back", () => Show(Screen.Main));
            BuildControls();
        }

        /// <summary>The controls reference as a small table: action, keyboard, gamepad.</summary>
        void BuildControls()
        {
            const float headerY = -56f;
            const float rowHeight = 24f;
            int rows = Controls.GetLength(0);
            float tableBottom = headerY - 26f - rows * rowHeight;
            var box = Box("Controls", SideX, BoxWidth, -tableBottom + 60f);
            Caption(box, "CONTROLS");

            float[] columns = { Margin, 270f, 380f };
            float[] widths = { 240f, 104f, BoxWidth - 380f - Margin };
            string[] headers = { "ACTION", "KEYBOARD", "GAMEPAD" };
            for (int c = 0; c < headers.Length; c++)
                UIKit.Label(headers[c], box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(columns[c], headerY), new Vector2(widths[c], 22f), headers[c], 14, TextAnchor.MiddleLeft, UIKit.Dim, true);

            for (int r = 0; r < rows; r++)
            {
                float y = headerY - 26f - r * rowHeight;
                if (r % 2 == 0)
                    UIKit.Panel("Stripe", box, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(BoxWidth - Margin, rowHeight), new Color(1f, 1f, 1f, 0.04f));
                for (int c = 0; c < columns.Length; c++)
                    UIKit.Label(Controls[r, c], box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(columns[c], y), new Vector2(widths[c], rowHeight), Controls[r, c], 15, TextAnchor.MiddleLeft, c == 0 ? Color.white : UIKit.Accent);
            }

            Body(box, "Notes", tableBottom - 10f, 44f, "Hold Use item to charge it. Look back + Use item fires backward.", 14, UIKit.Dim);
        }

        void BuildCredits()
        {
            Heading("CREDITS");
            const float textHeight = 100f;
            var box = Box("Credits", 0f, 820f, Margin + textHeight + 16f + ItemSpacing + Margin);
            Body(box, "Text", -Margin, textHeight, CreditsText, 18, Color.white);
            menu = BoxMenu(box, -Margin - textHeight - 16f);
            menu.Button("Back", () => Show(Screen.Main));
        }

        // ---------------------------------------------------------------- loop

        void Update()
        {
            MenuCursor.Keep();
            foreach (var p in pedestals)
                if (p != null) p.Rotate(0f, 25f * Time.unscaledDeltaTime, 0f);

            // The press that opened a screen must not also act on it.
            if (Time.frameCount == shownFrame || Time.unscaledTime - shownTime < 0.2f)
                return;

            switch (screen)
            {
                case Screen.Title:
                    titleBlink += Time.unscaledDeltaTime;
                    if (titlePrompt != null) titlePrompt.enabled = Mathf.Repeat(titleBlink, 1.2f) < 0.8f;
                    if (anyPressed) Show(Screen.Main);
                    break;
                case Screen.Join:
                    UpdateJoin();
                    break;
                case Screen.Garage:
                    UpdateGarage();
                    break;
                default:
                    menu?.Handle(anyInput);
                    if (anyInput.Cancel && screen != Screen.Main)
                    {
                        Audio.MenuSound.Back();
                        if (screen == Screen.Setup) Show(Screen.Garage);
                        else if (screen != Screen.Main) Show(Screen.Main);
                    }

                    break;
            }
        }

        void UpdateJoin()
        {
            // The mouse belongs to the keyboard player: a click joins or continues like Enter,
            // a right click backs out like Esc.
            var mouse = Mouse.current;
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool rightClick = mouse != null && mouse.rightButton.wasPressedThisFrame;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || click;
                bool back = keyboard.escapeKey.wasPressedThisFrame || rightClick;
                HandleJoinDevice(keyboard, confirm, back);
            }

            foreach (var pad in Gamepad.all)
                HandleJoinDevice(pad, pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame, pad.buttonEast.wasPressedThisFrame);

            for (int i = 0; i < 2; i++)
            {
                if (seatStatus[i] == null) continue;
                seatStatus[i].text = i < seats.Count ? DeviceName(seats[i].slot) + (i == 0 ? "  -  press again to continue" : "  -  joined") : "Press Enter / A / click to join";
                seatStatus[i].color = i < seats.Count ? Color.white : UIKit.Dim;
            }
        }

        void HandleJoinDevice(InputDevice device, bool confirm, bool back)
        {
            int owner = seats.FindIndex(s => System.Array.IndexOf(s.slot.devices, device) >= 0);
            if (back)
            {
                if (owner >= 0)
                {
                    RemoveSeat(owner);
                }
                else if (seats.Count == 0)
                {
                    Show(Screen.Main);
                }

                return;
            }

            if (!confirm)
                return;
            if (owner == 0)
            {
                Show(Screen.Garage);
                return;
            }

            if (owner < 0 && seats.Count < 2)
            {
                var devices = device is Keyboard && Mouse.current != null ? new InputDevice[] { device, Mouse.current } : new[] { device };
                Playtest.Telemetry.Event("join", ("player", seats.Count + 1), ("device", device.displayName));
                AddSeat(new PlayerSlot { index = seats.Count, devices = devices, chassis = seats.Count % 3, color = seats.Count });
            }
        }

        void UpdateGarage()
        {
            bool allReady = seats.Count > 0;
            foreach (var seat in seats)
            {
                seat.list?.Handle(seat.input);
                if (seat.input.Cancel)
                {
                    Audio.MenuSound.Back();
                    if (seat.ready)
                    {
                        seat.ready = false;
                        Changed(seat);
                    }
                    else
                    {
                        Show(Screen.Join);
                        return;
                    }
                }

                allReady &= seat.ready;
            }

            if (allReady)
            {
                RaceSetup.Players.Clear();
                foreach (var seat in seats)
                    RaceSetup.Players.Add(seat.slot);
                foreach (var seat in seats)
                    seat.ready = false;
                Show(Screen.Setup);
            }
        }

        void StartRace()
        {
            RaceSetup.Players.Clear();
            foreach (var seat in seats)
                RaceSetup.Players.Add(seat.slot);
            RaceSetup.NoPlayers = false;
            RaceSetup.AiCount = RaceSetup.AiCars;
            ClearPreviews();
            SceneManager.LoadScene(raceScene);
        }

        // ---------------------------------------------------------------- seats and previews

        void AddSeat(PlayerSlot slot)
        {
            slot.index = seats.Count;
            slot.assists = ArcadeIndex();
            var seat = new Seat { slot = slot };
            if (slot.devices != null && slot.devices.Length > 0)
            {
                seat.actions = Instantiate(InputSystem.actions);
                seat.actions.devices = new ReadOnlyArray<InputDevice>(slot.devices);
                seat.actions.FindActionMap("Driving")?.Disable();
            }

            seat.input = new MenuInput(seat.actions != null ? seat.actions : InputSystem.actions);
            seats.Add(seat);
        }

        void RemoveSeat(int index)
        {
            var seat = seats[index];
            DestroySeat(seat);
            seats.RemoveAt(index);
            for (int i = 0; i < seats.Count; i++)
                seats[i].slot.index = i;
        }

        void ClearSeats()
        {
            foreach (var seat in seats)
                DestroySeat(seat);
            seats.Clear();
            ClearPreviews();
        }

        void DestroySeat(Seat seat)
        {
            if (seat.preview != null) Destroy(seat.preview);
            if (seat.actions != null)
            {
                seat.actions.Disable();
                Destroy(seat.actions);
            }
        }

        void ClearPreviews()
        {
            foreach (var seat in seats)
            {
                if (seat.preview != null) Destroy(seat.preview);
                seat.preview = null;
            }
        }

        void UpdatePreviews()
        {
            bool show = screen == Screen.Garage || screen == Screen.Setup;
            for (int i = 0; i < seats.Count; i++)
            {
                var seat = seats[i];
                if (seat.preview != null)
                {
                    Destroy(seat.preview);
                    seat.preview = null;
                }

                if (!show || pedestals == null || pedestals.Length == 0)
                    continue;
                var pedestal = pedestals[seats.Count == 1 ? 0 : Mathf.Min(i + 1, pedestals.Length - 1)];
                var entry = assets.chassis[Mathf.Clamp(seat.slot.chassis, 0, assets.chassis.Length - 1)];
                var car = Instantiate(entry.prefab, pedestal.position, pedestal.rotation, pedestal);
                car.enabled = false;
                car.Body.isKinematic = true;
                CarPaint.Apply(car.gameObject, assets.playerColors[Mathf.Clamp(seat.slot.color, 0, assets.playerColors.Length - 1)]);
                SitOnFloor(car.transform, pedestal.position.y);
                seat.preview = car.gameObject;
            }
        }

        /// <summary>Moves a preview car up or down so its lowest visible point rests on the floor.</summary>
        static void SitOnFloor(Transform car, float floorY)
        {
            float lowest = float.PositiveInfinity;
            foreach (var r in car.GetComponentsInChildren<Renderer>())
            {
                if (r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer))
                    lowest = Mathf.Min(lowest, r.bounds.min.y);
            }

            if (!float.IsPositiveInfinity(lowest))
                car.position += Vector3.up * (floorY - lowest);
        }

        // ---------------------------------------------------------------- names

        string[] ChassisNames()
        {
            var names = new string[assets.chassis.Length];
            for (int i = 0; i < names.Length; i++) names[i] = assets.chassis[i].displayName;
            return names;
        }

        /// <summary>Everyone drives with the Arcade assists; the slot keeps its index for the playtest log.</summary>
        int ArcadeIndex()
        {
            var profiles = assets.assistProfiles;
            for (int i = 0; i < profiles.Length; i++)
                if (profiles[i] != null && profiles[i].displayName == "Arcade")
                    return i;
            return Mathf.Max(0, profiles.Length - 1);
        }

        static string DeviceName(PlayerSlot slot)
        {
            if (slot.devices == null || slot.devices.Length == 0) return "ANY DEVICE";
            if (slot.devices[0] is Keyboard)
                return slot.devices.Length > 1 ? "KEYBOARD + MOUSE" : "KEYBOARD";
            return slot.devices[0].displayName.ToUpperInvariant();
        }
    }
}
