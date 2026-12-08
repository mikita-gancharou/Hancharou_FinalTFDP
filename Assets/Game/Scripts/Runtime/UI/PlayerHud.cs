using Racing.Data;
using Racing.Race;
using Racing.Track;
using UnityEngine;
using UnityEngine.UI;

namespace Racing.UI
{
    /// <summary>
    /// One player's HUD in their half of the screen (GDD §14.2). Corners hold the numbers, the
    /// centre is kept for the road and alerts.
    /// </summary>
    public sealed class PlayerHud : MonoBehaviour
    {
        const int StripWidth = 460;

        /// <summary>How far before the joker split the HUD starts counting down to it.</summary>
        const float JokerCue = 160f;

        public RaceManager race;
        public RaceCar car;
        public Camera view;
        public RaceCar other;

        Text position, positionOf, lap, time, best;
        Text joker, slipstream;
        Image[] dots;
        Image[] slotFrames = new Image[2];
        Text[] slotLabels = new Text[2];
        Image chargeFill;
        RectTransform chargeBar;
        Image chassisFill;
        Text speed, gear;
        Image rpmFill, nitroFill;
        Image alertBand;
        Text alert;
        Text countdown;
        Text marker;
        RectTransform root;
        int lastLap;
        string jokerSide = "";
        int jokerCuedLap;

        public void Build(Canvas canvas)
        {
            root = UIKit.Stretch("HUD", canvas.transform);

            // Top left: position, lap, times.
            var tl = UIKit.Panel("TopLeft", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(270f, 118f), UIKit.Band).transform;
            position = UIKit.Label("Position", tl, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -2f), new Vector2(90f, 70f), "1", 56, TextAnchor.UpperLeft, Color.white, true);
            positionOf = UIKit.Label("Of", tl, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(62f, -32f), new Vector2(60f, 30f), "/8", 20, TextAnchor.UpperLeft, UIKit.Dim, true);
            lap = UIKit.Label("Lap", tl, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -8f), new Vector2(140f, 30f), "LAP 1/3", 20, TextAnchor.UpperLeft, UIKit.Accent, true);
            time = UIKit.Label("Time", tl, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -40f), new Vector2(140f, 26f), "0:00.00", 20, TextAnchor.UpperLeft, Color.white);
            best = UIKit.Label("Best", tl, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -88f), new Vector2(250f, 22f), "BEST --:--.--", 15, TextAnchor.UpperLeft, UIKit.Dim);

            // Top centre: progress strip and joker status.
            var strip = UIKit.Panel("Strip", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(StripWidth, 8f), new Color(1f, 1f, 1f, 0.35f)).transform;
            UIKit.Panel("Finish", strip, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 22f), Color.white);
            int count = race.Cars.Count;
            dots = new Image[count];
            for (int i = 0; i < count; i++)
            {
                var c = race.Cars[i];
                float size = c == car ? 18f : c.IsPlayer ? 15f : 11f;
                dots[i] = UIKit.Panel("Dot", strip, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), c.color);
                if (c.IsPlayer)
                    UIKit.Label("Tag", dots[i].transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(30f, 16f), "P" + (c.playerIndex + 1), 13, TextAnchor.UpperCenter, Color.white, true);
            }

            joker = UIKit.Label("Joker", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(560f, 22f), "JOKER REQUIRED", 16, TextAnchor.UpperCenter, UIKit.Accent, true);
            jokerSide = JokerSide(car.track);
            slipstream = UIKit.Label("Slipstream", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(300f, 22f), "SLIPSTREAM", 16, TextAnchor.UpperCenter, new Color(0.5f, 0.9f, 1f), true);

            // Top right: item slots and charge.
            for (int i = 0; i < 2; i++)
            {
                slotFrames[i] = UIKit.Panel("Slot" + i, root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f - (1 - i) * 138f, -14f), new Vector2(130f, 56f), UIKit.Band);
                slotLabels[i] = UIKit.Label("Item", slotFrames[i].transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(126f, 50f), "", 15, TextAnchor.MiddleCenter, Color.white, true);
            }

            // Which buttons fire and swap, on this player's own devices.
            string use = Button("UseItem"), swap = Button("SwapItem");
            UIKit.Label("ItemKeys", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -72f), new Vector2(330f, 22f),
                $"{use}  use    {swap}  swap", 16, TextAnchor.UpperRight, Color.white, true);
            chargeBar = UIKit.Bar("Charge", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -96f), new Vector2(224f, 10f), UIKit.Accent, out chargeFill);

            // Chassis health: a thin bar over the speedometer.
            UIKit.Bar("Chassis", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 136f), new Vector2(250f, 8f), Color.green, out chassisFill);

            // Bottom right: speed, gear, rpm, nitro.
            var br = UIKit.Panel("Speedo", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 14f), new Vector2(250f, 118f), UIKit.Band).transform;
            speed = UIKit.Label("Speed", br, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-64f, 0f), new Vector2(150f, 60f), "0", 48, TextAnchor.UpperRight, Color.white, true);
            UIKit.Label("Unit", br, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -30f), new Vector2(50f, 24f), "km/h", 14, TextAnchor.UpperRight, UIKit.Dim);
            gear = UIKit.Label("Gear", br, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -6f), new Vector2(50f, 50f), "1", 40, TextAnchor.UpperLeft, UIKit.Accent, true);
            UIKit.Bar("Rpm", br, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(226f, 12f), new Color(0.95f, 0.95f, 0.95f), out rpmFill);
            UIKit.Panel("Redline", br, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(113f, 36f), new Vector2(26f, 12f), new Color(0.9f, 0.1f, 0.1f, 0.6f));
            UIKit.Bar("Nitro", br, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(226f, 16f), new Color(0.2f, 0.8f, 1f), out nitroFill);
            UIKit.Label("NitroLabel", br, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 13f), new Vector2(200f, 16f), $"NITRO  {Button("Nitro")}", 12, TextAnchor.LowerLeft, Color.black, true);

            // Centre: alerts and countdown.
            alertBand = UIKit.Panel("AlertBand", root, new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 46f), UIKit.Band);
            alert = UIKit.Label("Alert", alertBand.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 46f), "", 24, TextAnchor.MiddleCenter, Color.white, true);
            countdown = UIKit.Label("Countdown", root, new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 160f), "", 120, TextAnchor.MiddleCenter, Color.white, true);

            if (other != null)
                marker = UIKit.Label("Marker", root, new Vector2(0f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(60f, 24f), "P" + (other.playerIndex + 1), 20, TextAnchor.LowerCenter, other.color, true);
        }

        void LateUpdate()
        {
            if (car == null || root == null)
                return;

            int cars = race.Cars.Count;
            position.text = car.Position.ToString();
            positionOf.text = "/" + cars;
            int lapNow = car.CurrentLap;
            lap.text = car.Finished ? "FINISHED" : $"LAP {lapNow}/{race.Laps}";
            float lapTime = race.Racing && !car.Finished ? race.RaceTime - car.LapStart : car.LastLap;
            time.text = UIKit.Time(car.Finished ? car.FinishTime : race.RaceTime);
            best.text = $"LAP {UIKit.Time(Mathf.Max(0f, lapTime))}   BEST {UIKit.Time(car.BestLap)}";

            if (lapNow != lastLap)
            {
                if (lapNow == race.Laps && race.Laps > 1 && race.Racing && !car.Finished)
                    car.Alert(car.track.HasJoker && !car.JokerTaken ? "FINAL LAP - JOKER REQUIRED" : "FINAL LAP", UIKit.Accent, 2.5f);
                lastLap = lapNow;
            }

            float length = car.track.Length;
            for (int i = 0; i < cars && i < dots.Length; i++)
            {
                var c = race.Cars[i];
                float x = Mathf.Repeat(c.Distance, length) / length * StripWidth;
                dots[i].rectTransform.anchoredPosition = new Vector2(x, 0f);
                if (c == car) dots[i].transform.SetAsLastSibling();
            }

            UpdateJoker();
            slipstream.enabled = car.Nitro != null && car.Nitro.InSlipstream;

            var items = car.Items;
            for (int i = 0; i < 2; i++)
            {
                var item = items != null ? items.slots[i] : null;
                bool active = items != null && items.Active == i;
                slotLabels[i].text = item != null ? item.displayName.ToUpperInvariant() : "-";
                slotLabels[i].color = item != null ? item.color : UIKit.Dim;
                slotFrames[i].color = active ? new Color(0.25f, 0.2f, 0.08f, 0.9f) : UIKit.Band;
                slotFrames[i].rectTransform.localScale = Vector3.one * (active ? 1.06f : 0.92f);
            }

            bool charging = items != null && items.Charging && items.ActiveItem != null;
            chargeBar.gameObject.SetActive(charging);
            if (charging)
            {
                UIKit.SetBar(chargeFill, items.Charge / Mathf.Max(0.01f, items.ActiveItem.maxChargeSeconds));
                chargeFill.color = items.LockTarget != null ? new Color(1f, 0.25f, 0.2f) : UIKit.Accent;
            }

            var damage = car.Damage;
            if (damage != null)
            {
                UIKit.SetBar(chassisFill, damage.ChassisFraction);
                chassisFill.color = Health(damage.ChassisFraction);
            }

            var controller = car.Car;
            float kmh = controller.SpeedKmh;
            speed.text = Mathf.RoundToInt(kmh).ToString();
            gear.text = controller.Gear < 0 ? "R" : controller.Gear == 0 ? "N" : controller.Gear.ToString();
            float maxRpm = controller.stats != null ? controller.stats.maxRpm : 7000f;
            UIKit.SetBar(rpmFill, controller.EngineRpm / maxRpm);
            rpmFill.color = controller.EngineRpm > maxRpm * 0.9f ? new Color(1f, 0.3f, 0.2f) : new Color(0.95f, 0.95f, 0.95f);
            UIKit.SetBar(nitroFill, car.Nitro != null ? car.Nitro.meter : 0f);
            nitroFill.color = car.Nitro != null && car.Nitro.Boosting ? Color.white : new Color(0.2f, 0.8f, 1f);

            // Alerts: wrong way and the train beat everything else.
            string text = null;
            Color color = Color.white;
            if (car.WrongWay)
            {
                text = "WRONG WAY";
                color = new Color(1f, 0.3f, 0.2f);
            }
            else if (TrainWarning())
            {
                text = "TRAIN INCOMING";
                color = new Color(1f, 0.85f, 0.2f);
            }
            else if (Time.time < car.AlertUntil)
            {
                text = car.AlertText;
                color = car.AlertColor;
            }

            alertBand.enabled = !string.IsNullOrEmpty(text);
            alert.text = text ?? "";
            alert.color = color;

            countdown.text = race.CountdownText;
            countdown.color = race.CountdownText == "GO!" ? new Color(0.3f, 1f, 0.3f) : Color.white;

            if (marker != null && view != null)
            {
                Vector3 world = other.transform.position + Vector3.up * 2.4f;
                Vector3 screen = view.WorldToScreenPoint(world);
                bool visible = screen.z > 0f && view.pixelRect.Contains(screen);
                marker.enabled = visible;
                if (visible)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, view, out var local);
                    marker.rectTransform.anchoredPosition = local + root.rect.size * 0.5f;
                }
            }
        }

        bool TrainWarning()
        {
            var train = car.track.train;
            if (train == null || !train.Warning)
                return false;
            float gap = car.track.main.Delta(car.Distance, car.track.crossingDistance);
            return gap > -10f && gap < 300f;
        }

        string Button(string action) => car.Driver != null && car.Driver.Source is Racing.Players.PlayerDriverInput input ? input.ButtonFor(action) : "";

        static Color Health(float f) => f > 0.6f ? new Color(0.35f, 0.9f, 0.35f) : f > 0.3f ? new Color(1f, 0.8f, 0.2f) : f > 0f ? new Color(1f, 0.3f, 0.2f) : new Color(0.25f, 0.25f, 0.25f);

        /// <summary>
        /// The joker line: a countdown to the split with the side the joker road leaves on, and a
        /// centre alert on the first and the final lap. Once the joker is taken the line goes.
        /// </summary>
        void UpdateJoker()
        {
            var track = car.track;
            if (!track.HasJoker || car.Finished || car.JokerTaken)
            {
                joker.text = "";
                return;
            }

            joker.color = UIKit.Accent;

            if (car.OnJoker)
            {
                joker.text = "IN JOKER";
                return;
            }

            float ahead = track.main.Delta(car.Distance, track.jokerSplit);
            bool near = ahead > 0f && ahead < JokerCue && race.Racing;
            float penalty = race.Settings != null ? race.Settings.jokerPenaltySeconds : 0f;
            if (!near)
            {
                joker.text = penalty > 0f ? $"JOKER ONCE PER RACE  (+{penalty:0}s IF SKIPPED)" : "JOKER ONCE PER RACE";
                return;
            }

            joker.text = $"JOKER IN {ahead:0} M  >>  {jokerSide}";
            int lap = car.CurrentLap;
            if (jokerCuedLap != lap && (lap == 1 || lap == race.Laps))
            {
                jokerCuedLap = lap;
                car.Alert(lap == race.Laps && race.Laps > 1 ? $"LAST CHANCE: JOKER >> {jokerSide}" : $"JOKER AHEAD >> {jokerSide}", UIKit.Accent, 2f);
            }
        }

        /// <summary>Which way the joker road leaves the main loop, as the driver should steer.</summary>
        static string JokerSide(RaceTrack track)
        {
            if (track == null || !track.HasJoker)
                return "";
            Vector3 into = track.joker.PositionAt(Mathf.Min(30f, track.joker.length * 0.25f));
            track.main.Nearest(into, track.jokerSplit, 80f, out float lateral, out _);
            return lateral >= 0f ? "KEEP RIGHT" : "KEEP LEFT";
        }
    }
}
