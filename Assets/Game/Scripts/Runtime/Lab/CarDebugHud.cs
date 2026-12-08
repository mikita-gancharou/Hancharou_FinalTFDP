using System.Text;
using Racing.Driving;
using UnityEngine;

namespace Racing.Lab
{
    /// <summary>
    /// Telemetry overlay for tuning: speed, engine, slip, g-forces, per-wheel tyre state, plus the
    /// frame rate, how fast game time runs against the clock, and the last 0-100 km/h time.
    /// </summary>
    public sealed class CarDebugHud : MonoBehaviour
    {
        static readonly string[] WheelNames = { "FL", "FR", "RL", "RR" };

        public CarController target;
        [Tooltip("Optional: shows its help line at the bottom.")]
        public CarLab lab;

        readonly StringBuilder text = new();
        GUIStyle style;
        GUIStyle helpStyle;

        // Frame rate and game speed, measured over half-second windows.
        int frames;
        float windowStart;
        float windowGameStart;
        float framesPerSecond;
        float gameSpeed = 1f;

        // 0-100 km/h in real seconds, from the moment the car leaves a standstill.
        bool atStandstill;
        bool timing;
        float launchTime;
        float lastZeroTo100 = -1f;

        void Update()
        {
            frames++;
            float now = Time.unscaledTime;
            if (now - windowStart >= 0.5f)
            {
                framesPerSecond = frames / (now - windowStart);
                gameSpeed = (Time.time - windowGameStart) / (now - windowStart);
                frames = 0;
                windowStart = now;
                windowGameStart = Time.time;
            }

            if (target == null)
                return;

            float kmh = target.SpeedKmh;
            if (kmh < 0.5f)
            {
                atStandstill = true;
                timing = false;
            }
            else if (atStandstill && target.AppliedThrottle > 0.05f && target.Gear != Gearbox.Reverse)
            {
                atStandstill = false;
                timing = true;
                launchTime = now;
            }

            if (timing && kmh >= 100f)
            {
                lastZeroTo100 = now - launchTime;
                timing = false;
            }
        }

        void OnGUI()
        {
            if (target == null || target.stats == null)
                return;

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            style ??= new GUIStyle(GUI.skin.label) { fontSize = 20, richText = true };
            helpStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };

            text.Clear();
            string assists = target.assists != null ? target.assists.displayName : "none";
            string gear = target.Gear == Gearbox.Reverse ? "R" : target.Gear.ToString();
            text.AppendLine($"<b>{target.stats.displayName}</b>   assists: <b>{assists}</b>");
            text.AppendLine($"<size=34><b>{target.SpeedKmh:0}</b></size> km/h    gear <b>{gear}</b>{(target.IsShifting ? "…" : "")}    {target.EngineRpm:0} rpm");
            text.AppendLine($"throttle {target.AppliedThrottle:0.00}   brake {target.AppliedBrake:0.00}   steer {target.SteerAngle:0.0}°");
            text.AppendLine($"body slip {target.BodySlipAngle:0}°   lateral {target.LateralG:0.00} g   long {target.LongitudinalG:0.00} g");
            string zeroTo100 = lastZeroTo100 > 0f ? $"{lastZeroTo100:0.0} s" : "stop, then floor it";
            string speedWarning = gameSpeed < 0.97f ? "   <color=#ff6060><b>slower than real time</b></color>" : "";
            text.AppendLine($"0-100 km/h: <b>{zeroTo100}</b>   {framesPerSecond:0} fps   game speed {gameSpeed * 100f:0}%{speedWarning}");
            text.AppendLine();
            text.AppendLine("wheel     load       slip ratio    slip angle    surface");

            for (int i = 0; i < target.WheelCount; i++)
            {
                var wheel = target.GetWheel(i);
                string label = i < WheelNames.Length ? WheelNames[i] : i.ToString();
                if (!wheel.Grounded)
                {
                    text.AppendLine($"{label}        air");
                    continue;
                }

                string surface = wheel.Surface != null ? wheel.Surface.displayName : "-";
                text.AppendLine($"{label}     {wheel.Load,6:0} N     {wheel.SlipRatio,6:0.00}        {wheel.SlipAngle,6:0.0}°       {surface}");
            }

            GUI.Box(new Rect(10f, 10f, 640f, 360f), GUIContent.none);
            GUI.Label(new Rect(22f, 16f, 620f, 350f), text.ToString(), style);

            if (lab != null)
            {
                GUI.Box(new Rect(10f, height - 74f, width - 20f, 64f), GUIContent.none);
                GUI.Label(new Rect(20f, height - 70f, width - 40f, 60f), lab.HelpText, helpStyle);
            }
        }
    }
}
