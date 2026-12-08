using System.Collections.Generic;
using Racing.AI;
using Racing.Audio;
using Racing.Cameras;
using Racing.Combat;
using Racing.Data;
using Racing.Driving;
using Racing.Effects;
using Racing.Players;
using Racing.Track;
using Racing.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing.Race
{
    /// <summary>
    /// Runs a race on the track in this scene (GDD §11): grid, split-screen cameras and HUDs,
    /// countdown with start lights and launch timing, positions, slipstream, the show's air
    /// drops, the train clock, finish, pause and results. AI fill the grid ahead of the players.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class RaceManager : MonoBehaviour
    {
        const float IntroSeconds = 2f;
        const float FirstDrop = 6f;
        const float DropPeriod = 28f;
        const float ResultsDelay = 3.5f;
        const float LaunchWindow = 0.35f;

        public RaceAssets assets;
        public RaceTrack track;
        public Renderer[] startLamps;
        public Material lampRed, lampGreen, lampOff;
        public string menuScene = "MainMenu";

        public RaceAssets Assets => assets;
        public RaceSettings Settings => assets != null ? assets.settings : null;
        public readonly List<RaceCar> Cars = new();
        public readonly List<RaceCar> Players = new();
        public int Laps { get; private set; } = 3;
        public float RaceTime { get; private set; }
        public bool Racing { get; private set; }
        public bool Finished { get; private set; }
        public string CountdownText { get; private set; } = "";
        public bool Paused { get; private set; }

        enum Phase
        {
            Intro,
            Countdown,
            Racing,
            Results,
        }

        Phase phase;
        float phaseTime;
        int lastBeep = 99;
        float nextDrop = FirstDrop;
        float allDoneAt = -1f;
        readonly List<ChaseCamera> cameras = new();
        readonly List<InputActionAsset> playerActions = new();
        ChaseCamera spectator;
        int watched;
        MenuInput menuInput;
        MenuList pauseMenu, resultsMenu;
        Canvas overlay;
        GameObject pausePanel, resultsPanel;
        Text banner, resultsTable;
        Text watchInfo, watchBoard, watchCountdown;
        readonly Dictionary<RaceCar, float> launchThrottle = new();
        bool launchJudged;

        void Awake()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Audio.MenuSound.Configure(assets);
        }

        void Start()
        {
            RaceSetup.EnsureDefaults();
            Laps = Mathf.Max(1, RaceSetup.Laps);
            AudioListener.volume = RaceSetup.MasterVolume;

            SpawnGrid();
            SetupCameras();
            BuildOverlay();
            foreach (var car in Cars)
                SetFrozen(car, true);
            SetLamps(0, false);
            if (track.train != null)
            {
                track.train.Clock = -1f;
                if (Settings != null)
                {
                    track.train.period = Settings.trainPeriodSeconds;
                    track.train.warning = Settings.trainWarningSeconds;
                }
            }
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            foreach (var actions in playerActions)
            {
                if (actions != null)
                {
                    actions.Disable();
                    Destroy(actions);
                }
            }
        }

        // ---------------------------------------------------------------- grid

        void SpawnGrid()
        {
            int players = RaceSetup.NoPlayers ? 0 : Mathf.Min(2, RaceSetup.Players.Count);
            int ai = Mathf.Clamp(RaceSetup.AiCount, 0, 8 - players);
            float pace = PaceFor(RaceSetup.Difficulty);
            int slot = 0;

            var profiles = assets.aiDrivers;
            for (int i = 0; i < ai; i++)
            {
                var profile = profiles.Length > 0 ? profiles[i % profiles.Length] : null;
                int chassis = profile != null && profile.chassis >= 0 ? profile.chassis : Random.Range(0, assets.chassis.Length);
                var color = profile != null ? profile.livery : Color.gray;
                string name = profile != null ? profile.displayName : $"AI {i + 1}";
                Spawn(Mathf.Clamp(chassis, 0, assets.chassis.Length - 1), color, track.GridSlot(slot++), name, -1, ArcadeAssist(), profile, pace);
            }

            for (int p = 0; p < players; p++)
            {
                var setup = RaceSetup.Players[p];
                var color = assets.playerColors.Length > 0 ? assets.playerColors[Mathf.Clamp(setup.color, 0, assets.playerColors.Length - 1)] : Color.white;
                Spawn(Mathf.Clamp(setup.chassis, 0, assets.chassis.Length - 1), color, track.GridSlot(slot++), "P" + (p + 1), p, ArcadeAssist(),
                    profiles.Length > 0 ? profiles[0] : null, 1f, setup);
            }
        }

        /// <summary>
        /// How hard the computer drivers push, as a factor on the corner speeds their car's grip
        /// allows on the racing line (AIDriver.TargetSpeed), before skill and braking margin:
        /// Easy 0.82, Normal 0.92, Hard 0.94. Hard went to 1 after the morning playtests of
        /// 2026-12-04, where the player pulled 4-5 s a lap on it, and back down once the bots
        /// had a proper racing line after the 15:42 one: at 1 they went off 21 times in two laps,
        /// at 0.96 between 4 and 10.
        /// </summary>
        public static float PaceFor(int difficulty) => difficulty switch { 0 => 0.82f, 2 => 0.94f, _ => 0.92f };

        /// <summary>The Arcade profile: what every car drives with since the garage stopped offering a choice.</summary>
        AssistProfile ArcadeAssist()
        {
            foreach (var profile in assets.assistProfiles)
                if (profile != null && profile.displayName == "Arcade")
                    return profile;
            return Assist(assets.assistProfiles.Length - 1);
        }

        AssistProfile Assist(int index) =>
            assets.assistProfiles.Length == 0 ? null : assets.assistProfiles[Mathf.Clamp(index, 0, assets.assistProfiles.Length - 1)];

        void Spawn(int chassis, Color color, Pose pose, string name, int playerIndex, AssistProfile assists,
            AIDriverProfile profile, float pace, PlayerSlot setup = null)
        {
            var entry = assets.chassis[chassis];
            var car = Instantiate(entry.prefab, pose.position, pose.rotation);
            car.name = $"{name} ({entry.displayName})";
            car.assists = assists;
            Paint(car.gameObject, color);

            var go = car.gameObject;
            go.AddComponent<CarEffects>();
            var damage = go.AddComponent<CarDamage>();
            damage.Setup(assets);
            var nitro = go.AddComponent<CarNitro>();
            if (assets.flame != null)
            {
                var flame = Instantiate(assets.flame, go.transform);
                var box = go.GetComponent<BoxCollider>();
                flame.transform.localPosition = box != null ? box.center + new Vector3(0.35f, -box.size.y * 0.25f, -box.size.z * 0.5f - 0.2f) : new Vector3(0f, 0f, -2.3f);
                flame.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                nitro.SetFlame(flame);
            }

            var items = go.AddComponent<CarItems>();
            items.assets = assets;
            var sound = go.AddComponent<CarAudio>();
            sound.engine = entry.engine;
            sound.engineClipRpm = entry.engineClipRpm;
            sound.engineHigh = entry.engineHigh;
            sound.engineHighRpm = entry.engineHighRpm;
            sound.soundRpmScale = entry.soundRpmScale;
            sound.skid = assets.skid;
            sound.gravel = assets.gravel;
            sound.wind = assets.wind;
            sound.nitroLoop = assets.nitroLoop;
            sound.local = playerIndex >= 0;

            if (assets.dust != null)
            {
                var dust = Instantiate(assets.dust, go.transform);
                dust.transform.localPosition = Vector3.zero;
                go.AddComponent<CarDust>().dust = dust.GetComponent<ParticleSystem>();
            }

            if (assets.splash != null)
            {
                var splash = Instantiate(assets.splash, go.transform);
                splash.transform.localPosition = Vector3.zero;
                if (!go.TryGetComponent(out CarDust effects))
                    effects = go.AddComponent<CarDust>();
                effects.splash = splash.GetComponent<ParticleSystem>();
            }

            var raceCar = go.AddComponent<RaceCar>();
            raceCar.driverName = name;
            raceCar.color = color;
            raceCar.playerIndex = playerIndex;

            var ai = go.AddComponent<AIDriver>();
            ai.profile = profile;
            ai.pace = pace;

            IDriverInput source = ai;
            IDriverInput autopilot = null;
            if (playerIndex >= 0)
            {
                autopilot = ai;
                if (!RaceSetup.Autopilot)
                {
                    var input = go.AddComponent<PlayerDriverInput>();
                    input.Bind(ActionsFor(setup));
                    source = input;
                }
            }

            raceCar.Init(this, track, source, autopilot);
            raceCar.OnRespawned += c =>
            {
                foreach (var cam in cameras)
                    if (cam != null && cam.target == c.Car) cam.Snap();
            };

            Cars.Add(raceCar);
            if (playerIndex >= 0)
                Players.Add(raceCar);
        }

        InputActionAsset ActionsFor(PlayerSlot setup)
        {
            if (setup == null || setup.devices == null || setup.devices.Length == 0)
                return InputSystem.actions;
            var copy = Instantiate(InputSystem.actions);
            copy.name = "Controls P" + (setup.index + 1);
            copy.devices = new ReadOnlyArray<InputDevice>(setup.devices);
            playerActions.Add(copy);
            return copy;
        }

        static void Paint(GameObject car, Color color) => CarPaint.Apply(car, color);

        static void SetFrozen(RaceCar car, bool frozen)
        {
            car.Frozen = frozen;
            car.Car.Body.constraints = frozen
                ? RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationY
                : RigidbodyConstraints.None;
        }

        // ---------------------------------------------------------------- cameras and UI

        void SetupCameras()
        {
            int n = Players.Count;
            if (n == 0)
            {
                var cam = MakeCamera("Spectator", new Rect(0f, 0f, 1f, 1f), 0, true);
                spectator = cam.GetComponent<ChaseCamera>();
                spectator.target = Cars.Count > 0 ? Cars[0].Car : null;
                return;
            }

            for (int i = 0; i < n; i++)
            {
                Rect rect = n == 1 ? new Rect(0f, 0f, 1f, 1f)
                    : RaceSetup.VerticalSplit ? new Rect(i * 0.5f, 0f, 0.5f, 1f)
                    : new Rect(0f, i == 0 ? 0.5f : 0f, 1f, 0.5f);
                var cam = MakeCamera("Camera P" + (i + 1), rect, i, i == 0);
                var chase = cam.GetComponent<ChaseCamera>();
                chase.target = Players[i].Car;
                if (n == 2 && !RaceSetup.VerticalSplit)
                {
                    chase.baseFov = 48f;
                    chase.maxFov = 60f;
                    chase.distance = 7.4f;
                    chase.height = 2.5f;
                }

                var canvas = UIKit.Canvas("HUD P" + (i + 1), cam);
                var hud = canvas.gameObject.AddComponent<PlayerHud>();
                hud.race = this;
                hud.car = Players[i];
                hud.view = cam;
                hud.other = n == 2 ? Players[1 - i] : null;
                hud.Build(canvas);
            }
        }

        Camera MakeCamera(string name, Rect rect, int depth, bool listener)
        {
            var go = new GameObject(name);
            var cam = go.AddComponent<Camera>();
            cam.rect = rect;
            cam.depth = depth;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 900f;
            if (listener)
                go.AddComponent<AudioListener>();
            var chase = go.AddComponent<ChaseCamera>();
            cameras.Add(chase);
            return cam;
        }

        void BuildOverlay()
        {
            menuInput = new MenuInput(InputSystem.actions);
            overlay = UIKit.Canvas("Race Overlay", null, 10);
            banner = UIKit.Label("Banner", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(900f, 80f),
                $"{track.displayName.ToUpperInvariant()}  -  {Laps} LAPS", 48, TextAnchor.MiddleCenter, Color.white, true);

            if (Players.Count == 0)
            {
                // Watching: who the camera follows, the order, the countdown and the keys.
                watchInfo = UIKit.Label("Watching", overlay.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(1000f, 44f), "", 30, TextAnchor.MiddleCenter, Color.white, true);
                watchBoard = UIKit.Label("Order", overlay.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -70f), new Vector2(320f, 300f), "", 20, TextAnchor.UpperLeft, Color.white, true);
                watchCountdown = UIKit.Label("Countdown", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(400f, 200f), "", 150, TextAnchor.MiddleCenter, Color.white, true);
                UIKit.Label("Keys", overlay.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(1000f, 30f), "<- ->  other car      Esc / Start  pause", 20, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.7f));
            }

            pausePanel = UIKit.Panel("Pause", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 330f), new Color(0f, 0f, 0f, 0.85f)).gameObject;
            UIKit.Label("Title", pausePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -16f), new Vector2(400f, 60f), "PAUSED", 44, TextAnchor.MiddleCenter, UIKit.Accent, true);
            pauseMenu = new MenuList(pausePanel.transform, new Vector2(0.5f, 1f), new Vector2(0f, -100f), 360f, 30, 52f, TextAnchor.MiddleCenter);
            pauseMenu.Button("Resume", () => SetPaused(false));
            pauseMenu.Button("Restart", Restart);
            pauseMenu.Button("Garage", () => Leave(true));
            pauseMenu.Button("Main menu", () => Leave(false));
            pausePanel.SetActive(false);

            resultsPanel = UIKit.Panel("Results", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 600f), new Color(0f, 0f, 0f, 0.88f)).gameObject;
            UIKit.Label("Title", resultsPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(900f, 60f), "RESULTS", 44, TextAnchor.MiddleCenter, UIKit.Accent, true);
            resultsTable = UIKit.Label("Table", resultsPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(1100f, 340f), "", 22, TextAnchor.UpperLeft, Color.white);
            resultsMenu = new MenuList(resultsPanel.transform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), 360f, 28, 44f, TextAnchor.MiddleCenter);
            resultsMenu.Button("Rematch", Restart);
            resultsMenu.Button("Garage", () => Leave(true));
            resultsMenu.Button("Main menu", () => Leave(false));
            resultsPanel.SetActive(false);
        }

        // ---------------------------------------------------------------- flow

        void Update()
        {
            if (phase != Phase.Results && PausePressed())
            {
                SetPaused(!Paused);
                // The press that opened the menu is also this frame's cancel: don't let it close it again.
                if (Paused)
                    return;
            }

            UpdateWatchHud();

            if (Paused)
            {
                pauseMenu.Handle(menuInput);
                if (menuInput.Cancel)
                {
                    Audio.MenuSound.Back();
                    SetPaused(false);
                }
                return;
            }

            float dt = Time.deltaTime;
            phaseTime += dt;
            switch (phase)
            {
                case Phase.Intro:
                    if (phaseTime >= IntroSeconds)
                    {
                        phase = Phase.Countdown;
                        phaseTime = 0f;
                        banner.enabled = false;
                    }

                    break;
                case Phase.Countdown:
                {
                    int n = 3 - Mathf.FloorToInt(phaseTime);
                    if (n != lastBeep && n >= 1)
                    {
                        lastBeep = n;
                        Sfx.Play2D(assets.beepLow, 0.8f);
                        SetLamps(4 - n, false);
                    }

                    CountdownText = n >= 1 ? n.ToString() : "";
                    if (phaseTime >= 3f)
                        Go();
                    break;
                }
                case Phase.Racing:
                    RaceTime += dt;
                    if (RaceTime > 1.2f)
                        CountdownText = "";
                    if (!launchJudged)
                        JudgeLaunch();
                    if (track.train != null)
                        track.train.Clock = RaceTime;
                    if (spectator != null)
                    {
                        if (!Paused && ordered.Count > 0)
                            watched = Mathf.Clamp(watched + menuInput.Step().x, 0, ordered.Count - 1);
                        spectator.target = ordered.Count > 0 ? ordered[watched].Car : Leader()?.Car;
                    }
                    break;
                case Phase.Results:
                    resultsMenu.Handle(menuInput);
                    break;
            }
        }

        bool PausePressed()
        {
            bool pressed = false;
            foreach (var car in Players)
            {
                if (car.Driver?.Source is PlayerDriverInput input && input.ConsumePause())
                    pressed = true;
            }

            // Watching: Esc or B (the menu's cancel, which also catches quick taps) or Start.
            if (Players.Count == 0 && !Paused && menuInput.Cancel)
                pressed = true;
            if (Players.Count == 0 && Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame)
                pressed = true;
            return pressed;
        }

        void UpdateWatchHud()
        {
            if (watchInfo == null)
                return;
            watchCountdown.text = CountdownText;
            if (ordered.Count == 0)
                return;
            var car = ordered[Mathf.Clamp(watched, 0, ordered.Count - 1)];
            watchInfo.text = car.Finished
                ? $"WATCHING  {car.driverName.ToUpperInvariant()}   P{car.Position}   FINISHED"
                : $"WATCHING  {car.driverName.ToUpperInvariant()}   P{car.Position}/{ordered.Count}   LAP {Mathf.Clamp(car.CurrentLap, 1, Laps)}/{Laps}";
            var board = new System.Text.StringBuilder();
            foreach (var other in ordered)
                board.Append(other == car ? "> " : "   ").Append(other.Position).Append("  ").Append(other.driverName).Append('\n');
            watchBoard.text = board.ToString();
        }

        void SetPaused(bool paused)
        {
            Paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            pausePanel.SetActive(paused);
            pauseMenu.Select(0);
        }

        void Go()
        {
            phase = Phase.Racing;
            phaseTime = 0f;
            Racing = true;
            RaceTime = 0f;
            CountdownText = "GO!";
            Sfx.Play2D(assets.beepHigh, 0.9f);
            SetLamps(0, true);
            foreach (var car in Cars)
            {
                SetFrozen(car, false);
                launchThrottle[car] = car.Driver != null ? car.Driver.RawThrottle : 0f;
                if (!car.IsPlayer && car.TryGetComponent(out AIDriver ai) && Random.value < (ai.profile != null ? ai.profile.skill : 0.6f) * 0.6f)
                    car.Nitro?.Burst(0.9f);
            }
        }

        /// <summary>Hitting the throttle just after the lights go green is a perfect start; holding it through them spins the wheels.</summary>
        void JudgeLaunch()
        {
            if (RaceTime > LaunchWindow)
            {
                launchJudged = true;
                return;
            }

            foreach (var car in Players)
            {
                if (!launchThrottle.TryGetValue(car, out float atGo) || atGo < -0.5f)
                    continue;
                if (atGo > 0.5f)
                {
                    car.Alert("WHEELSPIN!", new Color(1f, 0.5f, 0.2f), 1.5f);
                    launchThrottle[car] = -1f;
                }
                else if (car.Driver.RawThrottle > 0.5f)
                {
                    car.Alert("PERFECT START!", new Color(0.4f, 1f, 0.4f), 1.5f);
                    car.Nitro?.Burst(1.2f);
                    launchThrottle[car] = -1f;
                }
            }
        }

        void SetLamps(int redsLit, bool green)
        {
            if (startLamps == null)
                return;
            for (int i = 0; i < startLamps.Length; i++)
            {
                if (startLamps[i] == null) continue;
                startLamps[i].sharedMaterial = green ? lampGreen : i < redsLit ? lampRed : lampOff;
            }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            foreach (var car in Cars)
                car.Tick(RaceTime, Racing, dt);

            if (Racing)
            {
                Slipstream();
                CheckFinishes();
                if (RaceTime >= nextDrop && !Finished)
                {
                    nextDrop += DropPeriod;
                    DropCrates();
                }
            }

            UpdatePositions();
        }

        void Slipstream()
        {
            foreach (var a in Cars)
            {
                bool inSlip = false;
                var body = a.Car.Body;
                if (body.linearVelocity.magnitude > 15f)
                {
                    foreach (var b in Cars)
                    {
                        if (b == a) continue;
                        Vector3 rel = a.transform.position - b.transform.position;
                        float behind = -Vector3.Dot(rel, b.transform.forward);
                        if (behind < 3f || behind > 28f) continue;
                        float side = Mathf.Abs(Vector3.Dot(rel, b.transform.right));
                        if (side > 2.2f + behind * 0.06f) continue;
                        if (b.Car.ForwardSpeed < 15f) continue;
                        inSlip = true;
                        break;
                    }
                }

                if (a.Nitro != null) a.Nitro.InSlipstream = inSlip;
                a.Car.DragScale = inSlip ? 0.55f : 1f;
            }
        }

        void CheckFinishes()
        {
            // After the results the clock stands still while the field drives on: a car crossing
            // the line then would finish at that frozen time (the playtest log of 2026-12-04 had
            // bots "finishing" second with 40 s laps after the table was up).
            if (Finished)
                return;

            foreach (var car in Cars)
            {
                if (car.Finished || car.LapsCompleted < Laps)
                    continue;
                float penalty = track.HasJoker && !car.JokerTaken && Settings != null ? Settings.jokerPenaltySeconds : 0f;
                car.Finish(RaceTime, penalty);
                UpdatePositions();
                car.Alert(penalty > 0f ? $"FINISHED {UIKit.Ordinal(car.Position)}  (+{penalty:0}s JOKER)" : $"FINISHED {UIKit.Ordinal(car.Position)}", UIKit.Accent, 4f);
            }

            bool done;
            if (Players.Count > 0)
            {
                done = true;
                foreach (var p in Players) done &= p.Finished;
            }
            else
            {
                done = true;
                foreach (var c in Cars) done &= c.Finished;
            }

            // Nobody waits forever for a stuck straggler.
            var leader = Leader();
            if (!done && leader != null && leader.Finished && RaceTime - leader.FinishTime > 90f)
                done = true;

            if (done && allDoneAt < 0f)
                allDoneAt = RaceTime;
            if (allDoneAt >= 0f && RaceTime - allDoneAt > ResultsDelay)
                ShowResults();
        }

        void UpdatePositions()
        {
            ordered.Clear();
            ordered.AddRange(Cars);
            ordered.Sort((a, b) =>
            {
                if (a.Finished != b.Finished) return a.Finished ? -1 : 1;
                if (a.Finished) return a.FinishTime.CompareTo(b.FinishTime);
                return b.Progress.CompareTo(a.Progress);
            });
            for (int i = 0; i < ordered.Count; i++)
                ordered[i].Position = i + 1;
        }

        readonly List<RaceCar> ordered = new();

        public RaceCar Leader() => ordered.Count > 0 ? ordered[0] : Cars.Count > 0 ? Cars[0] : null;

        void ShowResults()
        {
            if (phase == Phase.Results)
                return;
            phase = Phase.Results;
            Finished = true;
            UpdatePositions();
            string[] headers = { "POS", "DRIVER", "CAR", "TIME", "BEST LAP", "TAKEDOWNS" };
            // The Kenney face is wide: a time with a joker penalty needs about 250 px at 22 pt.
            float[] columns = { 20f, 100f, 340f, 490f, 770f, 940f };
            float Width(int c) => (c + 1 < columns.Length ? columns[c + 1] : 1100f) - columns[c] - 8f;
            for (int c = 0; c < headers.Length; c++)
                UIKit.Label(headers[c], resultsTable.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(columns[c], 0f), new Vector2(Width(c), 30f), headers[c], 18, TextAnchor.UpperLeft, UIKit.Dim, true);
            for (int r = 0; r < ordered.Count; r++)
            {
                var car = ordered[r];
                string time = car.Finished ? UIKit.Time(car.FinishTime) + (car.Penalty > 0f ? $"  (+{car.Penalty:0}s)" : "") : "DNF";
                string carName = car.Car.stats != null ? car.Car.stats.displayName : "";
                string[] cells = { car.Position.ToString(), car.driverName, carName, time, UIKit.Time(car.BestLap), car.Takedowns.ToString() };
                var color = car.IsPlayer ? UIKit.Accent : Color.white;
                for (int c = 0; c < cells.Length; c++)
                    UIKit.Label(cells[c], resultsTable.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(columns[c], -34f - r * 32f), new Vector2(Width(c), 30f), cells[c], 22, TextAnchor.UpperLeft, color, car.IsPlayer);
            }

            resultsPanel.SetActive(true);
            resultsMenu.Select(0);
        }

        void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        void Leave(bool garage)
        {
            Time.timeScale = 1f;
            RaceSetup.BackToGarage = garage;
            SceneManager.LoadScene(menuScene);
        }

        // ---------------------------------------------------------------- show

        void DropCrates()
        {
            if (assets.crate == null || Cars.Count == 0)
                return;
            RaceCar last = ordered.Count > 0 ? ordered[ordered.Count - 1] : Cars[0];
            int count = Mathf.Clamp(Cars.Count / 2 + 2, 3, 6);
            var main = track.main;
            Vector3 centre = Vector3.zero;
            for (int k = 0; k < count; k++)
            {
                float d = main.Wrap(last.Distance + 70f + k * 24f + Random.Range(0f, 12f));
                if (track.main.SurfaceAt(d) == (byte)RoadSurface.Water)
                    d = main.Wrap(d + 30f);
                float half = main.WidthAt(d) * 0.5f - 2.5f;
                Vector3 position = main.PositionAt(d) + main.RightAt(d) * Random.Range(-half, half) + Vector3.up * 34f;
                var crate = Instantiate(assets.crate, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                var c = crate.GetComponent<Crate>();
                if (c != null) c.race = this;
                centre += position;
            }

            centre /= count;
            if (assets.plane != null)
            {
                var plane = Instantiate(assets.plane);
                var fly = plane.AddComponent<Flyover>();
                fly.Begin(centre + Vector3.up * 22f, Random.insideUnitCircle.normalized, 70f);
            }

            Sfx.Play2D(assets.horn, 0.35f, 0.6f);
        }

        /// <summary>A weighted pick: the back of the pack gets more offense and mobility, the leader more defense.</summary>
        public ItemDefinition PickItem(RaceCar car)
        {
            if (assets.items.Length == 0)
                return null;
            float position = Cars.Count > 1 ? (car.Position - 1f) / (Cars.Count - 1f) : 0.5f;
            float total = 0f;
            foreach (var item in assets.items) total += item.DropWeight(position);
            float pick = Random.value * total;
            foreach (var item in assets.items)
            {
                pick -= item.DropWeight(position);
                if (pick <= 0f) return item;
            }

            return assets.items[assets.items.Length - 1];
        }

        /// <summary>0 at the front, rising to 1 for a car 150 m or more behind the leader.</summary>
        public float CatchUpFor(RaceCar car)
        {
            var leader = Leader();
            return leader == null ? 0f : Mathf.Clamp01((leader.Progress - car.Progress) / 150f);
        }

        public bool IsClear(Vector3 position, float radius, RaceCar except)
        {
            foreach (var car in Cars)
            {
                if (car != except && (car.transform.position - position).sqrMagnitude < radius * radius)
                    return false;
            }

            return true;
        }
    }
}
