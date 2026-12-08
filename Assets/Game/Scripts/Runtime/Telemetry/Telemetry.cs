using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Racing.Race;
using Racing.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing.Playtest
{
    /// <summary>
    /// Playtest recorder. Desktop builds write a session folder next to the game: events.jsonl
    /// (menus, race flow, laps, items, hits, respawns, pauses, errors, marks) and samples.csv
    /// (each player's car ten times a second). Every line carries the wall-clock time, so a
    /// screen recording made at the same time lines up with it. F8 or the right stick click
    /// drops a numbered mark and shows it on screen. Off in the editor and in WebGL;
    /// -notelemetry turns it off in a build.
    /// </summary>
    public sealed class Telemetry : MonoBehaviour
    {
        const float SampleInterval = 0.1f;
        const float PerfInterval = 5f;
        const float StallSeconds = 1f;

        public static Telemetry Instance { get; private set; }

        /// <summary>The session folder being written.</summary>
        public string Folder { get; private set; }

        public int Marks { get; private set; }

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        StreamWriter events, samples;
        float sessionStart;
        float nextSample, nextFlush;
        float perfStart;
        int perfFrames;
        float worstFrame;
        RaceManager race;
        bool wasRacing, wasPaused, wasFinished;
        readonly Dictionary<RaceCar, Watch> cars = new();
        Text markLabel;
        float markUntil;

        /// <summary>What was last seen of a car, to log changes.</summary>
        sealed class Watch
        {
            public int laps = -1, position, items;
            public bool onJoker, finished, wrongWay;
            public float alertUntil;
            public string slot0, slot1;
            public Action<float> onHit;
            public Action<Combat.CarDamage, Combat.CarDamage> onWrecked;
            public Action<RaceCar> onRespawned;
            public Action<float> onLanding, onBadLanding;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isEditor || Application.platform == RuntimePlatform.WebGLPlayer)
                return;
            if (Environment.GetCommandLineArgs().Contains("-notelemetry"))
                return;
            string game = Path.GetDirectoryName(Application.dataPath) ?? ".";
            Begin(Path.Combine(game, "Telemetry"));
        }

        /// <summary>Starts a session in a new folder under root. Tests call this directly.</summary>
        public static Telemetry Begin(string root)
        {
            if (Instance != null)
                return Instance;
            string folder = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", Invariant));
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Telemetry off: can't create {folder}: {e.Message}");
                return null;
            }

            var go = new GameObject("Telemetry");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<Telemetry>();
            t.Open(folder);
            return t;
        }

        /// <summary>Closes the session; the files stay.</summary>
        public static void End()
        {
            if (Instance != null)
                Destroy(Instance.gameObject);
        }

        /// <summary>Logs one event with any number of fields. Does nothing when no session runs.</summary>
        public static void Event(string type, params (string key, object value)[] fields)
        {
            if (Instance != null)
                Instance.Write(type, fields);
        }

        void Open(string folder)
        {
            Instance = this;
            Folder = folder;
            sessionStart = Time.realtimeSinceStartup;
            events = new StreamWriter(Path.Combine(folder, "events.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
            samples = new StreamWriter(Path.Combine(folder, "samples.csv"), false, new UTF8Encoding(false));
            samples.WriteLine("wall,t,race_t,player,x,y,z,yaw,pitch,roll,kmh,fwd_kmh,throttle,brake,steer,handbrake,nitro_btn,item_btn," +
                              "applied_throttle,applied_brake,steer_deg,gear,rpm,wheels,surface,slip_deg,lat_g,distance,lateral,lap,position," +
                              "on_joker,health,nitro_meter,boost,air");

            Write("session",
                ("date", DateTime.Now.ToString("yyyy-MM-dd", Invariant)),
                ("version", Application.version),
                ("platform", Application.platform.ToString()),
                ("screen", $"{Screen.width}x{Screen.height}"),
                ("fullscreen", Screen.fullScreen),
                ("gamepads", string.Join(", ", Gamepad.all.Select(g => g.displayName))));

            SceneManager.sceneLoaded += OnSceneLoaded;
            InputSystem.onDeviceChange += OnDeviceChange;
            Application.logMessageReceived += OnLog;
            BuildMarkLabel();
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        void OnDestroy()
        {
            if (Instance != this)
                return;
            Write("end");
            SceneManager.sceneLoaded -= OnSceneLoaded;
            InputSystem.onDeviceChange -= OnDeviceChange;
            Application.logMessageReceived -= OnLog;
            ForgetCars();
            events?.Dispose();
            samples?.Dispose();
            events = null;
            samples = null;
            Instance = null;
        }

        void OnApplicationQuit() => Write("quit");

        /// <summary>Alt+Tab and the like: a stall right after a focus change is the window system's, not the game's.</summary>
        void OnApplicationFocus(bool focused) => Write("focus", ("focused", focused));

        // ---------------------------------------------------------------- hooks

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Write("scene", ("name", scene.name));
            ForgetCars();
            race = null;
            wasRacing = wasPaused = wasFinished = false;
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (change is InputDeviceChange.Added or InputDeviceChange.Removed or InputDeviceChange.Disconnected or InputDeviceChange.Reconnected)
                Write("device", ("name", device.displayName), ("change", change.ToString()));
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
                Write("error", ("message", message), ("where", stack.Split('\n').FirstOrDefault() ?? ""));
        }

        // ---------------------------------------------------------------- per frame

        void Update()
        {
            Perf();
            Mark();

            if (race == null)
            {
                race = FindAnyObjectByType<RaceManager>();
                if (race == null)
                    return;
            }

            if (race.Cars.Count > 0 && cars.Count == 0)
                foreach (var car in race.Cars)
                    WatchCar(car);

            if (race.Racing && !wasRacing)
                Write("go", ("track", race.track != null ? race.track.displayName : ""), ("laps", race.Laps), ("ai", RaceSetup.AiCount),
                    ("difficulty", RaceSetup.Difficulty), ("players", PlayersText()));
            wasRacing = race.Racing;

            if (race.Paused != wasPaused)
                Write(race.Paused ? "pause" : "resume", ("race_t", race.RaceTime));
            wasPaused = race.Paused;

            foreach (var pair in cars)
                Changes(pair.Key, pair.Value);

            if (race.Finished && !wasFinished)
                Write("results", ("race_t", race.RaceTime), ("table", ResultsText()));
            wasFinished = race.Finished;

            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + SampleInterval;
                if (race.Racing && !race.Paused)
                    foreach (var car in race.Players)
                        Sample(car);
            }

            if (Time.unscaledTime >= nextFlush)
            {
                nextFlush = Time.unscaledTime + 1f;
                samples?.Flush();
            }
        }

        void Perf()
        {
            perfFrames++;
            worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime);
            // One frame over a second is logged on its own, so its moment is exact: it ended now.
            if (Time.unscaledDeltaTime > StallSeconds && Time.frameCount > 10)
                Write("stall", ("ms", Time.unscaledDeltaTime * 1000f));
            float elapsed = Time.realtimeSinceStartup - perfStart;
            if (elapsed < PerfInterval)
                return;
            Write("perf", ("fps", perfFrames / elapsed), ("worst_ms", worstFrame * 1000f));
            perfStart = Time.realtimeSinceStartup;
            perfFrames = 0;
            worstFrame = 0f;
        }

        void Mark()
        {
            bool pressed = Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame;
            foreach (var pad in Gamepad.all)
                pressed |= pad.rightStickButton.wasPressedThisFrame;
            if (pressed)
            {
                Marks++;
                Write("mark", ("n", Marks), ("race_t", race != null ? race.RaceTime : 0f));
                markLabel.text = "MARK " + Marks;
                markUntil = Time.unscaledTime + 1.5f;
            }

            markLabel.enabled = Time.unscaledTime < markUntil;
        }

        void BuildMarkLabel()
        {
            var canvas = UIKit.Canvas("Telemetry Mark", null, 100);
            canvas.transform.SetParent(transform, false);
            markLabel = UIKit.Label("Mark", canvas.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(300f, 50f),
                "", 36, TextAnchor.MiddleCenter, new Color(1f, 0.3f, 0.9f), true);
            markLabel.enabled = false;
        }

        // ---------------------------------------------------------------- cars

        void WatchCar(RaceCar car)
        {
            var w = new Watch { position = car.Position, laps = car.LapsCompleted };
            string who = Who(car);
            w.onRespawned = c => Write("respawn", ("car", who), ("reason", c.RespawnReason), ("from", c.RespawnedFrom), ("distance", c.Distance),
                ("race_t", race.RaceTime));
            car.OnRespawned += w.onRespawned;
            if (car.Damage != null)
            {
                w.onWrecked = (_, by) => Write("wreck", ("car", who), ("by", by != null && by.TryGetComponent(out RaceCar b) ? Who(b) : ""),
                    ("distance", car.Distance), ("race_t", race.RaceTime));
                car.Damage.OnWrecked += w.onWrecked;
                if (car.IsPlayer)
                {
                    w.onHit = amount => Write("hit", ("car", who), ("amount", amount), ("health", car.Damage.chassis),
                        ("kmh", car.Car.SpeedKmh), ("distance", car.Distance), ("race_t", race.RaceTime));
                    car.Damage.OnHit += w.onHit;
                }
            }

            if (car.IsPlayer && car.Nitro != null)
            {
                w.onLanding = air => Write("landing", ("car", who), ("air_s", air), ("distance", car.Distance), ("race_t", race.RaceTime));
                w.onBadLanding = air => Write("bad_landing", ("car", who), ("air_s", air), ("distance", car.Distance), ("race_t", race.RaceTime));
                car.Nitro.OnLanding += w.onLanding;
                car.Nitro.OnBadLanding += w.onBadLanding;
            }

            cars[car] = w;
        }

        void ForgetCars()
        {
            foreach (var pair in cars)
            {
                var car = pair.Key;
                var w = pair.Value;
                if (car == null)
                    continue;
                car.OnRespawned -= w.onRespawned;
                if (car.Damage != null)
                {
                    if (w.onWrecked != null) car.Damage.OnWrecked -= w.onWrecked;
                    if (w.onHit != null) car.Damage.OnHit -= w.onHit;
                }

                if (car.Nitro != null)
                {
                    if (w.onLanding != null) car.Nitro.OnLanding -= w.onLanding;
                    if (w.onBadLanding != null) car.Nitro.OnBadLanding -= w.onBadLanding;
                }
            }

            cars.Clear();
        }

        void Changes(RaceCar car, Watch w)
        {
            if (car == null)
                return;
            string who = Who(car);
            float t = race.RaceTime;

            if (car.Finished && !w.finished)
                Write("finish", ("car", who), ("position", car.Position), ("time", car.FinishTime), ("best_lap", car.BestLap), ("penalty", car.Penalty));
            w.finished = car.Finished;

            if (!car.IsPlayer)
                return;

            if (car.LapsCompleted > w.laps && w.laps >= 0)
                Write("lap", ("car", who), ("lap", car.LapsCompleted), ("time", car.LastLap), ("best", car.BestLap), ("position", car.Position), ("race_t", t));
            w.laps = car.LapsCompleted;

            if (race.Racing && car.Position != w.position)
                Write("position", ("car", who), ("from", w.position), ("to", car.Position), ("distance", car.Distance), ("race_t", t));
            w.position = car.Position;

            if (car.OnJoker != w.onJoker)
                Write(car.OnJoker ? "joker_in" : "joker_out", ("car", who), ("race_t", t));
            w.onJoker = car.OnJoker;

            if (car.WrongWay != w.wrongWay && car.WrongWay)
                Write("wrong_way", ("car", who), ("distance", car.Distance), ("race_t", t));
            w.wrongWay = car.WrongWay;

            if (car.AlertUntil != w.alertUntil && !string.IsNullOrEmpty(car.AlertText))
                Write("alert", ("car", who), ("text", car.AlertText), ("race_t", t));
            w.alertUntil = car.AlertUntil;

            var items = car.Items;
            if (items != null)
            {
                Slot(car, who, items.slots[0], ref w.slot0, t);
                Slot(car, who, items.slots[1], ref w.slot1, t);
            }
        }

        void Slot(RaceCar car, string who, Data.ItemDefinition item, ref string seen, float t)
        {
            string now = item != null ? item.displayName : null;
            if (now == seen)
                return;
            if (seen != null && now == null)
                Write("item_used", ("car", who), ("item", seen), ("kmh", car.Car.SpeedKmh), ("distance", car.Distance), ("race_t", t));
            else if (now != null)
                Write("item_got", ("car", who), ("item", now), ("position", car.Position), ("race_t", t));
            seen = now;
        }

        void Sample(RaceCar car)
        {
            var c = car.Car;
            var commands = c.Commands;
            var e = car.transform.eulerAngles;
            var p = car.transform.position;
            string surface = "";
            for (int i = 0; i < c.WheelCount; i++)
            {
                var wheel = c.GetWheel(i);
                if (wheel.Grounded && wheel.Surface != null)
                {
                    surface = wheel.Surface.displayName;
                    break;
                }
            }

            var sb = new StringBuilder(256);
            sb.Append(Wall()).Append(',').Append(F(Now())).Append(',').Append(F(race.RaceTime)).Append(',').Append(Who(car)).Append(',');
            sb.Append(F(p.x)).Append(',').Append(F(p.y)).Append(',').Append(F(p.z)).Append(',');
            sb.Append(F(e.y)).Append(',').Append(F(Signed(e.x))).Append(',').Append(F(Signed(e.z))).Append(',');
            sb.Append(F(c.SpeedKmh)).Append(',').Append(F(c.ForwardSpeed * 3.6f)).Append(',');
            sb.Append(F(commands.Throttle)).Append(',').Append(F(commands.Brake)).Append(',').Append(F(commands.Steer)).Append(',');
            sb.Append(commands.Handbrake ? 1 : 0).Append(',').Append(commands.Nitro ? 1 : 0).Append(',').Append(commands.UseItemHeld ? 1 : 0).Append(',');
            sb.Append(F(c.AppliedThrottle)).Append(',').Append(F(c.AppliedBrake)).Append(',').Append(F(c.SteerAngle)).Append(',');
            sb.Append(c.Gear).Append(',').Append(Mathf.RoundToInt(c.EngineRpm)).Append(',').Append(c.GroundedWheels).Append(',').Append(surface).Append(',');
            sb.Append(F(c.BodySlipAngle)).Append(',').Append(F(c.LateralG)).Append(',');
            sb.Append(F(car.Distance)).Append(',').Append(F(car.Lateral)).Append(',').Append(car.CurrentLap).Append(',').Append(car.Position).Append(',');
            sb.Append(car.OnJoker ? 1 : 0).Append(',').Append(F(car.Damage != null ? car.Damage.chassis : 0f)).Append(',');
            sb.Append(F(car.Nitro != null ? car.Nitro.meter : 0f)).Append(',').Append(car.Nitro != null && car.Nitro.Boosting ? 1 : 0).Append(',');
            sb.Append(F(car.Nitro != null ? car.Nitro.AirTime : 0f));
            samples.WriteLine(sb.ToString());
        }

        // ---------------------------------------------------------------- text

        static string Who(RaceCar car) => car.IsPlayer ? "P" + (car.playerIndex + 1) : car.driverName;

        static float Signed(float angle) => angle > 180f ? angle - 360f : angle;

        float Now() => Time.realtimeSinceStartup - sessionStart;

        static string Wall() => DateTime.Now.ToString("HH:mm:ss.fff", Invariant);

        static string F(float v) => float.IsInfinity(v) || float.IsNaN(v) ? "" : v.ToString("0.###", Invariant);

        string PlayersText()
        {
            var parts = new List<string>();
            foreach (var car in race.Players)
            {
                var slot = car.playerIndex >= 0 && car.playerIndex < RaceSetup.Players.Count ? RaceSetup.Players[car.playerIndex] : null;
                string devices = slot?.devices == null ? "any" : string.Join("+", slot.devices.Select(d => d.displayName));
                string assists = slot != null && race.Assets != null && slot.assists >= 0 && slot.assists < race.Assets.assistProfiles.Length
                    ? race.Assets.assistProfiles[slot.assists].displayName
                    : "";
                parts.Add($"{Who(car)} {car.Car.name} {assists} {devices}");
            }

            return string.Join("; ", parts);
        }

        string ResultsText()
        {
            var parts = race.Cars.OrderBy(c => c.Position).Select(c =>
                $"{c.Position} {Who(c)} {(c.Finished ? F(c.FinishTime) : "dnf")} best {F(c.BestLap)}");
            return string.Join("; ", parts);
        }

        void Write(string type, params (string key, object value)[] fields)
        {
            if (events == null)
                return;
            var sb = new StringBuilder(160);
            sb.Append("{\"wall\":\"").Append(Wall()).Append("\",\"t\":").Append(F(Now())).Append(",\"type\":\"").Append(type).Append('"');
            foreach (var (key, value) in fields)
            {
                sb.Append(",\"").Append(key).Append("\":");
                Json(sb, value);
            }

            sb.Append('}');
            events.WriteLine(sb.ToString());
        }

        static void Json(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null:
                    sb.Append("null");
                    break;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    break;
                case int i:
                    sb.Append(i.ToString(Invariant));
                    break;
                case float f:
                    if (float.IsInfinity(f) || float.IsNaN(f)) sb.Append("null");
                    else sb.Append(f.ToString("0.###", Invariant));
                    break;
                case Vector3 v:
                    sb.Append('[').Append(F(v.x)).Append(',').Append(F(v.y)).Append(',').Append(F(v.z)).Append(']');
                    break;
                default:
                    sb.Append('"');
                    foreach (char ch in value.ToString())
                    {
                        switch (ch)
                        {
                            case '"': sb.Append("\\\""); break;
                            case '\\': sb.Append("\\\\"); break;
                            case '\n': sb.Append("\\n"); break;
                            case '\r': break;
                            case '\t': sb.Append("\\t"); break;
                            default:
                                if (ch < ' ') sb.Append("\\u").Append(((int)ch).ToString("x4"));
                                else sb.Append(ch);
                                break;
                        }
                    }

                    sb.Append('"');
                    break;
            }
        }
    }
}
