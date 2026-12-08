using System;
using Racing.Data;
using Racing.Driving;
using UnityEngine;

namespace Racing.Race
{
    /// <summary>
    /// Everything the menus and the race spawn or play: car prefabs and their garage blurbs,
    /// assist profiles, AI drivers, items, effect prefabs, materials and sounds.
    /// The track builder fills it; scenes reference it.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Race Assets", fileName = "RaceAssets")]
    public sealed class RaceAssets : ScriptableObject
    {
        [Serializable]
        public sealed class ChassisEntry
        {
            public string displayName;
            public CarController prefab;
            [TextArea] public string blurb;
            [Range(0f, 1f)] public float speed = 0.5f;
            [Range(0f, 1f)] public float acceleration = 0.5f;
            [Range(0f, 1f)] public float handling = 0.5f;
            [Tooltip("Idle loop: the low layer of the engine.")]
            public AudioClip engine;
            [Tooltip("Engine rpm the idle loop stands for.")]
            public float engineClipRpm = 900f;
            [Tooltip("High layer: a loop at high rpm, crossfaded in as the revs rise.")]
            public AudioClip engineHigh;
            [Tooltip("Engine rpm the high loop stands for.")]
            public float engineHighRpm = 3000f;
            [Tooltip("Squeezes the rev range for the sound: 1 plays it as it is; a truck's recordings never rev as far as its gearbox does.")]
            [Range(0.3f, 1f)] public float soundRpmScale = 1f;
        }

        public RaceSettings settings;
        public ChassisEntry[] chassis = Array.Empty<ChassisEntry>();
        public AssistProfile[] assistProfiles = Array.Empty<AssistProfile>();
        public AIDriverProfile[] aiDrivers = Array.Empty<AIDriverProfile>();
        public ItemDefinition[] items = Array.Empty<ItemDefinition>();

        [Tooltip("Player paint colours, colourblind-safe.")]
        public Color[] playerColors = Array.Empty<Color>();
        public string[] playerColorNames = Array.Empty<string>();

        [Header("Prefabs")]
        public GameObject crate;
        public GameObject plane;
        public GameObject rocket;
        public GameObject oilSlick;
        public GameObject caltrops;
        public GameObject dust;
        public GameObject splash;
        public GameObject sparks;
        public GameObject smoke;
        public GameObject fire;
        public GameObject explosion;
        public GameObject flame;

        [Header("Materials")]
        public Material lineMaterial;
        public Material markerMaterial;

        [Header("Audio")]
        public AudioClip skid;
        public AudioClip gravel;
        public AudioClip wind;
        public AudioClip impact;
        public AudioClip scrape;
        public AudioClip explosionSound;
        public AudioClip rocketSound;
        public AudioClip pickup;
        public AudioClip beepLow;
        public AudioClip beepHigh;
        public AudioClip horn;
        public AudioClip nitroSound;

        [Tooltip("Loops on every car while its nitro pushes (Kenney Sci-Fi Sounds, thrusterFire_001).")]
        public AudioClip nitroLoop;
        public AudioClip music;

        [Header("Menu sounds")]
        public AudioClip uiMove;
        public AudioClip uiChange;
        public AudioClip uiAccept;
        public AudioClip uiBack;
    }
}
