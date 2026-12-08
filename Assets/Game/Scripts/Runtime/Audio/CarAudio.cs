using Racing.Driving;
using UnityEngine;

namespace Racing.Audio
{
    /// <summary>
    /// A car's running sounds from loops: engine pitched by rpm and louder on throttle, tyre
    /// squeal by slip on hard ground, gravel crunch by speed on loose ground, wind at speed,
    /// a thruster roar while the nitro pushes (meter or bottle), which kicks in high and settles.
    /// The player's own car plays flat (non-positional); everyone else is placed in the world.
    /// The engine is two recorded layers: the idle loop carries the low revs, the high loop
    /// takes over between 1.4 and 2.4 times the idle loop's rpm (equal-power crossfade), each
    /// pitched by rpm over the rpm it stands for, so the two agree on pitch through the blend.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarAudio : MonoBehaviour
    {
        public AudioClip engine;
        public float engineClipRpm = 900f;
        public AudioClip engineHigh;
        public float engineHighRpm = 3000f;
        [Range(0.3f, 1f)] public float soundRpmScale = 1f;
        public AudioClip skid;
        public AudioClip gravel;
        public AudioClip wind;
        public AudioClip nitroLoop;

        [Tooltip("Plays flat, for the player's own car.")]
        public bool local;

        CarController car;
        CarNitro nitro;
        AudioSource engineSource, engineHighSource, skidSource, gravelSource, windSource, nitroSource;

        /// <summary>Seconds the roar takes to come in and to die away.</summary>
        const float NitroAttack = 0.06f, NitroRelease = 0.3f;

        /// <summary>A push that starts after this long without one kicks in with a pitch drop.</summary>
        const float NitroRestart = 0.4f, NitroKickSeconds = 0.35f;

        float nitroOff = NitroRestart, nitroKick;

        /// <summary>Volume of the nitro roar now; 0 when silent.</summary>
        public float NitroVolume => nitroSource != null ? nitroSource.volume : 0f;

        const float BlendFrom = 1.4f, BlendTo = 2.4f;
        float throttleSmoothed;

        void Awake() => car = GetComponent<CarController>();

        void Start()
        {
            engineSource = Source(engine, 0.5f);
            engineHighSource = Source(engineHigh, 0f);
            skidSource = Source(skid, 0f);
            gravelSource = Source(gravel, 0f);
            windSource = local ? Source(wind, 0f) : null;
            nitro = GetComponent<CarNitro>();
            nitroSource = nitro != null ? Source(nitroLoop, 0f) : null;
        }

        AudioSource Source(AudioClip clip, float volume)
        {
            if (clip == null)
                return null;
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = volume;
            source.spatialBlend = local ? 0f : 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = 110f;
            source.dopplerLevel = 0.4f;
            source.playOnAwake = false;
            source.time = Random.Range(0f, clip.length * 0.9f);
            source.Play();
            return source;
        }

        void Update()
        {
            if (car == null || car.Body == null)
                return;
            float dt = Time.deltaTime;
            throttleSmoothed = Mathf.MoveTowards(throttleSmoothed, car.AppliedThrottle, dt * 4f);

            if (engineSource != null)
            {
                float idle = Mathf.Max(1f, engineClipRpm);
                float rpm = Mathf.Max(car.EngineRpm, idle * 0.85f);
                rpm = idle + (rpm - idle) * soundRpmScale;
                float level = (local ? 0.3f : 0.6f) * (0.5f + 0.5f * throttleSmoothed);
                float high = engineHighSource != null ? Mathf.InverseLerp(idle * BlendFrom, idle * BlendTo, rpm) : 0f;
                engineSource.pitch = Mathf.Clamp(rpm / idle, 0.5f, 3f);
                engineSource.volume = level * Mathf.Cos(high * Mathf.PI * 0.5f);
                if (engineHighSource != null)
                {
                    engineHighSource.pitch = Mathf.Clamp(rpm / Mathf.Max(1f, engineHighRpm), 0.3f, 3f);
                    engineHighSource.volume = level * Mathf.Sin(high * Mathf.PI * 0.5f);
                }
            }

            float slip = 0f, loose = 0f;
            int grounded = 0;
            for (int i = 0; i < car.WheelCount; i++)
            {
                var wheel = car.GetWheel(i);
                if (!wheel.Grounded)
                    continue;
                grounded++;
                bool dusty = wheel.Surface != null && wheel.Surface.emitsDust;
                float wheelSlip = Mathf.Max(Mathf.Abs(wheel.SlipRatio) * 2f, Mathf.Abs(wheel.SlipAngle) / 12f);
                if (dusty) loose += 1f;
                else slip = Mathf.Max(slip, wheelSlip);
            }

            float speed = car.Body.linearVelocity.magnitude;
            if (skidSource != null)
            {
                float target = Mathf.Clamp01((slip - 0.6f) * 0.8f) * Mathf.Clamp01(speed / 5f) * (local ? 0.35f : 0.6f);
                skidSource.volume = Mathf.MoveTowards(skidSource.volume, target, dt * 3f);
                skidSource.pitch = 0.9f + Mathf.Clamp01(slip - 0.6f) * 0.2f;
            }

            if (gravelSource != null)
            {
                float share = grounded > 0 ? loose / grounded : 0f;
                gravelSource.volume = share * Mathf.Clamp01(speed / 25f) * (local ? 0.35f : 0.55f);
                gravelSource.pitch = 0.8f + Mathf.Clamp01(speed / 40f) * 0.5f;
            }

            if (windSource != null)
            {
                windSource.volume = Mathf.Clamp01((speed - 10f) / 50f) * 0.3f;
                windSource.pitch = 0.8f + Mathf.Clamp01(speed / 60f) * 0.6f;
            }

            if (nitroSource != null)
            {
                // Boosting drops for a moment over every bump; only a real restart gets the kick.
                bool on = nitro.Boosting;
                if (on && nitroOff >= NitroRestart)
                    nitroKick = 1f;
                nitroOff = on ? 0f : nitroOff + dt;
                nitroKick = Mathf.MoveTowards(nitroKick, 0f, dt / NitroKickSeconds);
                float level = (local ? 0.45f : 0.7f) * (nitro.Bursting ? 1.15f : 1f) * (1f + 0.3f * nitroKick);
                float target = on ? level : 0f;
                nitroSource.volume = Mathf.MoveTowards(nitroSource.volume, target, dt * level / (on ? NitroAttack : NitroRelease));
                nitroSource.pitch = 0.75f + 0.25f * Mathf.Clamp01(speed / 50f) + 0.4f * nitroKick;
            }
        }
    }
}
