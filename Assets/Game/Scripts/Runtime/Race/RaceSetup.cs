using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Racing.Race
{
    /// <summary>One local player's choices from the menus.</summary>
    public sealed class PlayerSlot
    {
        public int index;

        /// <summary>Devices this player drives with; null means any device (one player, no menu).</summary>
        public InputDevice[] devices;

        public int chassis;
        public int color;

        /// <summary>
        /// Index into <c>RaceAssets.assistProfiles</c> (Sim, Sport, Arcade). Every player drives with
        /// Arcade; the race spawns them with it and the playtest log reads this.
        /// </summary>
        public int assists = 2;

        public bool UsesKeyboard
        {
            get
            {
                if (devices == null) return true;
                foreach (var d in devices)
                    if (d is Keyboard) return true;
                return false;
            }
        }
    }

    /// <summary>
    /// What the menus decided, carried into the race scene. Starting the race scene directly
    /// (Editor, tests) uses the defaults: one player on any device, three laps, six AI.
    /// </summary>
    public static class RaceSetup
    {
        public static readonly List<PlayerSlot> Players = new();
        public static int Laps = 3;

        /// <summary>Computer drivers in every race started from the menu.</summary>
        public const int AiCars = 6;

        public static int AiCount = AiCars;

        /// <summary>0 easy, 1 normal, 2 hard.</summary>
        public static int Difficulty = 1;

        public static bool VerticalSplit;
        public static float MasterVolume = 0.8f;

        /// <summary>Set by the menu after a race so it opens on the garage.</summary>
        public static bool BackToGarage;

        /// <summary>Spectator race with AI only, for tests and the attract mode.</summary>
        public static bool NoPlayers;

        /// <summary>Players keep their camera and HUD but the AI drives their car: the benchmark.</summary>
        public static bool Autopilot;

        public static void EnsureDefaults()
        {
            if (Players.Count == 0 && !NoPlayers)
                Players.Add(new PlayerSlot { index = 0 });
        }
    }
}
