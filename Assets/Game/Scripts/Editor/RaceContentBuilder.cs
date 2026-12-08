using Racing.Combat;
using Racing.Data;
using Racing.Driving;
using Racing.Race;
using UnityEditor;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Builds what every race needs besides the track: race settings, items, AI
    /// drivers, effect and pickup prefabs, generated sounds, and the RaceAssets list that ties
    /// them together. Data assets are created once and then belong to whoever tunes them;
    /// prefabs and the RaceAssets wiring are rebuilt on every run.
    /// </summary>
    public static class RaceContentBuilder
    {
        public const string AssetsPath = "Assets/Game/Data/RaceAssets.asset";
        const string DataRoot = "Assets/Game/Data";
        const string PrefabRoot = "Assets/Game/Prefabs/Race";

        [MenuItem("Tools/Racing/Build Race Content")]
        public static RaceAssets Build()
        {
            foreach (var folder in new[] { DataRoot + "/Race", DataRoot + "/Items", DataRoot + "/Drivers", PrefabRoot, ContentKit.ArtRoot })
                ContentKit.EnsureFolder(folder);

            AudioSynth.WriteAll();

            var assets = AssetDatabase.LoadAssetAtPath<RaceAssets>(AssetsPath);
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<RaceAssets>();
                AssetDatabase.CreateAsset(assets, AssetsPath);
            }

            assets.settings = Data<RaceSettings>($"{DataRoot}/Race/RaceSettings.asset", _ => { });
            assets.chassis = Chassis();
            assets.assistProfiles = new[]
            {
                AssetDatabase.LoadAssetAtPath<AssistProfile>($"{DataRoot}/Assists/Sim.asset"),
                AssetDatabase.LoadAssetAtPath<AssistProfile>($"{DataRoot}/Assists/Sport.asset"),
                AssetDatabase.LoadAssetAtPath<AssistProfile>($"{DataRoot}/Assists/Arcade.asset"),
            };
            assets.aiDrivers = Drivers();
            assets.items = Items();

            assets.playerColors = new[]
            {
                new Color(0.95f, 0.55f, 0.05f), new Color(0.35f, 0.7f, 0.95f), new Color(0f, 0.62f, 0.45f), new Color(0.95f, 0.9f, 0.25f),
                new Color(0f, 0.45f, 0.75f), new Color(0.84f, 0.32f, 0f), new Color(0.8f, 0.47f, 0.65f), new Color(0.88f, 0.88f, 0.86f),
            };
            assets.playerColorNames = new[] { "Orange", "Sky", "Teal", "Yellow", "Blue", "Vermilion", "Pink", "White" };

            var soft = ContentKit.Texture("Fx_Soft", 64, (x, y, s) =>
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s, s) * 0.5f) / (s * 0.5f);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (0.75f + 0.25f * ContentKit.Noise(x, y, s, 8, 3));
                return new Color(1f, 1f, 1f, a);
            }, alpha: true, wrap: TextureWrapMode.Clamp);
            var alphaFx = ContentKit.Particles("Fx_Alpha", soft, additive: false);
            var glowFx = ContentKit.Particles("Fx_Additive", soft, additive: true);

            assets.dust = Dust(alphaFx);
            assets.splash = Splash(alphaFx);
            assets.sparks = Sparks(glowFx);
            assets.smoke = Smoke(alphaFx);
            assets.fire = Fire(glowFx);
            assets.explosion = Explosion(glowFx, alphaFx);
            assets.flame = Flame(glowFx);

            assets.lineMaterial = ContentKit.Unlit("Cable", new Color(0.12f, 0.12f, 0.12f));
            assets.markerMaterial = ContentKit.Lit("Marker", Color.white, null, null, 0.4f);

            assets.crate = CratePrefab();
            assets.plane = PlanePrefab();
            assets.rocket = RocketPrefab(glowFx);
            assets.oilSlick = OilPrefab();
            assets.caltrops = CaltropsPrefab();

            assets.skid = Sound("skid");
            assets.gravel = Sound("gravel");
            assets.wind = Sound("wind");
            assets.impact = Sound("impact");
            assets.scrape = Sound("scrape");
            assets.explosionSound = Sound("explosion");
            assets.rocketSound = Sound("rocket");
            assets.pickup = Sound("pickup");
            assets.beepLow = Sound("beep_low");
            assets.beepHigh = Sound("beep_high");
            assets.horn = Sound("horn");
            assets.nitroSound = Sound("nitro");
            assets.nitroLoop = Sound("nitro_loop");
            assets.uiMove = Sound("ui_move");
            assets.uiChange = Sound("ui_change");
            assets.uiAccept = Sound("ui_accept");
            assets.uiBack = Sound("ui_back");

            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
            Debug.Log("RaceContentBuilder: race content built.");
            return assets;
        }

        /// <summary>
        /// A recorded clip from Assets/Game/Audio/Recorded (CC0, see CREDITS.md), or the synthesised
        /// placeholder of the same name where there is no recording (the countdown beeps).
        /// </summary>
        public static AudioClip Sound(string name)
        {
            var recorded = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RecordedAudio}/{name}.ogg");
            return recorded != null ? recorded : AudioSynth.Clip(name);
        }

        public const string RecordedAudio = "Assets/Game/Audio/Recorded";

        /// <summary>Loads a data asset, or creates it with a preset. Existing assets keep their tuning.</summary>
        static T Data<T>(string path, System.Action<T> preset) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
                return existing;
            var fresh = ScriptableObject.CreateInstance<T>();
            preset(fresh);
            AssetDatabase.CreateAsset(fresh, path);
            return fresh;
        }

        // ---------------------------------------------------------------- data

        static RaceAssets.ChassisEntry[] Chassis()
        {
            // The idle loop stands for the car's idle; the high loop's rpm keeps the ratio of the two
            // pitches in the recordings (Stray 3.4x idle, Outlaw a V8 at 3300, Mule a diesel at 2x idle).
            RaceAssets.ChassisEntry Entry(string name, string blurb, float speed, float acceleration, float handling, float idleRpm, float highRpm, float rpmScale) => new()
            {
                displayName = name,
                prefab = AssetDatabase.LoadAssetAtPath<CarController>($"Assets/Game/Prefabs/Cars/{name}.prefab"),
                blurb = blurb,
                speed = speed,
                acceleration = acceleration,
                handling = handling,
                engine = Sound($"engine_{name.ToLowerInvariant()}_idle"),
                engineClipRpm = idleRpm,
                engineHigh = Sound($"engine_{name.ToLowerInvariant()}_high"),
                engineHighRpm = highRpm,
                soundRpmScale = rpmScale,
            };

            return new[]
            {
                Entry("Stray", "All-wheel-drive hatch. Quick off the line and forgiving on gravel.", 0.6f, 0.85f, 0.8f, 1000f, 3400f, 0.85f),
                Entry("Outlaw", "Rear-drive V8. Fastest on the straights and happy to slide. Keep it pointed.", 0.85f, 0.6f, 0.5f, 800f, 3300f, 1f),
                Entry("Mule", "4x4 pickup. Heavy and tough: shrugs off hits, ruts and water.", 0.4f, 0.65f, 0.6f, 700f, 1400f, 0.47f),
            };
        }

        static AIDriverProfile[] Drivers()
        {
            AIDriverProfile Driver(string name, Color livery, int chassis, float skill, float aggression, float items, JokerStrategy joker, float margin) =>
                Data<AIDriverProfile>($"{DataRoot}/Drivers/{name.Replace(" ", "")}.asset", d =>
                {
                    d.displayName = name;
                    d.livery = livery;
                    d.chassis = chassis;
                    d.skill = skill;
                    d.aggression = aggression;
                    d.itemUsage = items;
                    d.jokerStrategy = joker;
                    d.brakingMargin = margin;
                    d.reactionSeconds = Mathf.Lerp(0.4f, 0.15f, skill);
                    d.catchUp = 0.3f;
                });

            return new[]
            {
                Driver("Rust Queen", new Color(0.8f, 0.15f, 0.15f), 1, 0.92f, 0.7f, 0.6f, JokerStrategy.FirstLap, 1.05f),
                Driver("Dozer", new Color(0.9f, 0.7f, 0.1f), 2, 0.72f, 0.95f, 0.5f, JokerStrategy.WhenDamaged, 1.15f),
                Driver("Ghost", new Color(0.82f, 0.84f, 0.9f), 0, 0.95f, 0.25f, 0.4f, JokerStrategy.LastLap, 1.05f),
                Driver("Sparks", new Color(0.2f, 0.55f, 0.95f), 0, 0.78f, 0.5f, 0.95f, JokerStrategy.WhenDamaged, 1.1f),
                Driver("Mad Hatch", new Color(0.55f, 0.25f, 0.75f), 0, 0.68f, 0.85f, 0.7f, JokerStrategy.FirstLap, 1.2f),
                Driver("Diesel", new Color(0.3f, 0.5f, 0.22f), 2, 0.75f, 0.6f, 0.5f, JokerStrategy.LastLap, 1.1f),
                Driver("Vulture", new Color(0.16f, 0.16f, 0.18f), 1, 0.84f, 0.65f, 0.8f, JokerStrategy.WhenDamaged, 1.1f),
            };
        }

        static ItemDefinition[] Items()
        {
            ItemDefinition Item(string name, ItemRole role, ItemKind kind, Color color, float power, float duration, bool chargeable, bool backward, float leaderWeight, float lastWeight) =>
                Data<ItemDefinition>($"{DataRoot}/Items/{name.Replace(" ", "")}.asset", i =>
                {
                    i.displayName = name;
                    i.role = role;
                    i.kind = kind;
                    i.color = color;
                    i.power = power;
                    i.duration = duration;
                    i.chargeable = chargeable;
                    i.maxChargeSeconds = 1f;
                    i.canUseBackward = backward;
                    i.dropWeightByPosition = AnimationCurve.Linear(0f, leaderWeight, 1f, lastWeight);
                });

            return new[]
            {
                Item("Rocket", ItemRole.Offense, ItemKind.Rocket, new Color(1f, 0.25f, 0.2f), 35f, 0f, true, true, 0.5f, 1.3f),
                Item("Harpoon", ItemRole.Offense, ItemKind.Harpoon, new Color(1f, 0.65f, 0.2f), 16f, 1.4f, false, true, 0.4f, 1.2f),
                Item("Caltrops", ItemRole.Trap, ItemKind.Caltrops, new Color(0.72f, 0.72f, 0.78f), 6f, 3f, true, true, 1.3f, 0.5f),
                Item("Oil", ItemRole.Trap, ItemKind.Oil, new Color(0.5f, 0.4f, 0.95f), 0f, 2f, false, true, 1.2f, 0.5f),
                Item("Repair Kit", ItemRole.Defense, ItemKind.Repair, new Color(0.4f, 1f, 0.5f), 40f, 0f, false, false, 0.9f, 1f),
                Item("Nitrous", ItemRole.Mobility, ItemKind.Nitrous, new Color(0.3f, 0.85f, 1f), 0f, 2.5f, false, false, 0.4f, 1.5f),
            };
        }

        // ---------------------------------------------------------------- effects

        static ParticleSystem NewSystem(string name, Material material, out GameObject root)
        {
            root = new GameObject(name);
            var ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            root.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            var shape = ps.shape;
            shape.enabled = false;
            return ps;
        }

        static Gradient Fade(Color from, Color to, float peak = 1f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.12f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        static GameObject Save(GameObject root, string name) => ContentKit.SavePrefab(root, $"{PrefabRoot}/{name}.prefab");

        static GameObject Dust(Material material)
        {
            var ps = NewSystem("Dust", material, out var root);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startColor = new Color(0.62f, 0.52f, 0.38f, 0.55f);
            main.gravityModifier = -0.03f;
            main.maxParticles = 400;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, Color.white, 0.8f);
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.5f;
            return Save(root, "Dust");
        }

        /// <summary>Spray off wheels in water: small pale drops that fall back within a second.</summary>
        static GameObject Splash(Material material)
        {
            var ps = NewSystem("Splash", material, out var root);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startColor = new Color(0.82f, 0.9f, 0.92f, 0.8f);
            main.gravityModifier = 1.4f;
            main.maxParticles = 600;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, Color.white, 1f);
            return Save(root, "Splash");
        }

        static GameObject Sparks(Material material)
        {
            var ps = NewSystem("Sparks", material, out var root);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 13f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = new Color(1f, 0.75f, 0.3f);
            main.gravityModifier = 1.2f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;
            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.05f;
            renderer.lengthScale = 1f;
            return Save(root, "Sparks");
        }

        static GameObject Smoke(Material material)
        {
            var ps = NewSystem("Smoke", material, out var root);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startColor = new Color(0.25f, 0.25f, 0.25f, 0.6f);
            main.gravityModifier = -0.15f;
            var emission = ps.emission;
            emission.rateOverTime = 14f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, new Color(0.6f, 0.6f, 0.6f), 0.9f);
            return Save(root, "Smoke");
        }

        static GameObject Fire(Material material)
        {
            var ps = NewSystem("Fire", material, out var root);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = new Color(1f, 0.5f, 0.12f);
            main.gravityModifier = -0.4f;
            var emission = ps.emission;
            emission.rateOverTime = 30f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.2f, 0.05f));
            return Save(root, "Fire");
        }

        static GameObject Explosion(Material glow, Material alpha)
        {
            var ps = NewSystem("Explosion", glow, out var root);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
            main.startColor = new Color(1f, 0.6f, 0.2f);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40) });
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.6f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(1f, 0.9f, 0.5f), new Color(0.8f, 0.15f, 0.02f));
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 3f;

            var smokeGo = new GameObject("Smoke");
            smokeGo.transform.SetParent(root.transform, false);
            var smoke = smokeGo.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            smokeGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = alpha;
            var sm = smoke.main;
            sm.loop = false;
            sm.duration = 0.5f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            sm.startSize = new ParticleSystem.MinMaxCurve(2f, 4f);
            sm.startColor = new Color(0.18f, 0.17f, 0.16f, 0.8f);
            sm.gravityModifier = -0.1f;
            var se = smoke.emission;
            se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 18) });
            var ss = smoke.shape;
            ss.shapeType = ParticleSystemShapeType.Sphere;
            ss.radius = 1f;
            var sc = smoke.colorOverLifetime;
            sc.enabled = true;
            sc.color = Fade(Color.white, Color.white, 0.85f);
            var sd = smoke.limitVelocityOverLifetime;
            sd.enabled = true;
            sd.drag = 2f;
            return Save(root, "Explosion");
        }

        static GameObject Flame(Material material)
        {
            var ps = NewSystem("NitroFlame", material, out var root);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startColor = new Color(0.45f, 0.7f, 1f);
            var emission = ps.emission;
            emission.rateOverTime = 70f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.05f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(0.9f, 0.95f, 1f), new Color(0.2f, 0.35f, 1f));
            return Save(root, "NitroFlame");
        }

        // ---------------------------------------------------------------- pickups and weapons

        internal static Texture2D RustTexture() => ContentKit.Texture("Rust", 128, (x, y, s) =>
        {
            float n = ContentKit.Fractal(x, y, s, 11);
            float spots = Mathf.Clamp01((ContentKit.Noise(x, y, s, 16, 12) - 0.55f) * 4f);
            var metal = Color.Lerp(new Color(0.55f, 0.55f, 0.56f), new Color(0.75f, 0.75f, 0.76f), n);
            return Color.Lerp(metal, new Color(0.5f, 0.27f, 0.12f), spots);
        });

        static GameObject CratePrefab()
        {
            var wood = ContentKit.Texture("Crate", 128, (x, y, s) =>
            {
                bool frame = x < 10 || x >= s - 10 || y < 10 || y >= s - 10 || Mathf.Abs(x - y) < 7;
                float grain = ContentKit.Noise(x, y * 8, s, 4, 21) * 0.15f;
                var c = frame ? new Color(0.45f, 0.3f, 0.15f) : new Color(0.68f, 0.5f, 0.28f);
                return c * (0.9f + grain);
            });
            var crateMaterial = ContentKit.Lit("Crate", Color.white, wood, Vector2.one, 0.1f);
            var canopy = ContentKit.Lit("Parachute", new Color(0.95f, 0.45f, 0.1f), null, null, 0.2f);
            var cord = ContentKit.Unlit("Cord", new Color(0.85f, 0.85f, 0.8f));
            var beacon = ContentKit.Emissive("Beacon", new Color(1f, 0.85f, 0.3f), 3f);

            var root = new GameObject("Crate");
            var body = root.AddComponent<Rigidbody>();
            body.mass = 60f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var solid = root.AddComponent<BoxCollider>();
            solid.size = Vector3.one * 1.3f;
            var pickup = root.AddComponent<BoxCollider>();
            pickup.isTrigger = true;
            pickup.size = new Vector3(3.4f, 2.6f, 3.4f);
            ContentKit.Primitive(PrimitiveType.Cube, "Box", root.transform, Vector3.zero, Vector3.one * 1.3f, crateMaterial);
            ContentKit.Primitive(PrimitiveType.Sphere, "Beacon", root.transform, new Vector3(0f, 0.75f, 0f), Vector3.one * 0.3f, beacon);

            var chute = new GameObject("Parachute").transform;
            chute.SetParent(root.transform, false);
            ContentKit.Primitive(PrimitiveType.Sphere, "Canopy", chute, new Vector3(0f, 5.2f, 0f), new Vector3(4.6f, 1.6f, 4.6f), canopy);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                var top = Quaternion.Euler(0f, a, 0f) * new Vector3(2f, 4.7f, 0f);
                var bottom = new Vector3(0f, 0.65f, 0f);
                var line = ContentKit.Primitive(PrimitiveType.Cylinder, "Cord", chute, (top + bottom) * 0.5f, new Vector3(0.04f, (top - bottom).magnitude * 0.5f, 0.04f), cord);
                line.transform.localRotation = Quaternion.FromToRotation(Vector3.up, top - bottom);
            }

            root.AddComponent<Crate>().parachute = chute.gameObject;
            return Save(root, "Crate");
        }

        static GameObject PlanePrefab()
        {
            var hull = ContentKit.Lit("PlaneHull", new Color(0.45f, 0.48f, 0.4f), RustTexture(), new Vector2(2f, 2f), 0.3f, 0.3f);
            var dark = ContentKit.Lit("PlaneDark", new Color(0.15f, 0.15f, 0.15f), null, null, 0.3f);
            var root = new GameObject("CargoPlane");
            var fuselage = ContentKit.Primitive(PrimitiveType.Capsule, "Fuselage", root.transform, Vector3.zero, new Vector3(3.2f, 11f, 3.2f), hull);
            fuselage.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ContentKit.Primitive(PrimitiveType.Cube, "Wing", root.transform, new Vector3(0f, 0.9f, 1.5f), new Vector3(30f, 0.35f, 4f), hull);
            ContentKit.Primitive(PrimitiveType.Cube, "Tailplane", root.transform, new Vector3(0f, 0.8f, -9.5f), new Vector3(10f, 0.25f, 2.2f), hull);
            ContentKit.Primitive(PrimitiveType.Cube, "Fin", root.transform, new Vector3(0f, 2.8f, -9.6f), new Vector3(0.3f, 4f, 2.6f), hull);
            foreach (float x in new[] { -8f, -4f, 4f, 8f })
            {
                var engine = ContentKit.Primitive(PrimitiveType.Cylinder, "Engine", root.transform, new Vector3(x, 0.4f, 2.6f), new Vector3(1.1f, 1.4f, 1.1f), dark);
                engine.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            return Save(root, "CargoPlane");
        }

        static GameObject RocketPrefab(Material glow)
        {
            var body = ContentKit.Lit("RocketBody", new Color(0.85f, 0.85f, 0.8f), null, null, 0.5f, 0.3f);
            var tip = ContentKit.Emissive("RocketTip", new Color(1f, 0.25f, 0.15f), 2f);
            var root = new GameObject("Rocket");
            ContentKit.Primitive(PrimitiveType.Capsule, "Body", root.transform, Vector3.zero, new Vector3(0.28f, 0.55f, 0.28f), body);
            ContentKit.Primitive(PrimitiveType.Sphere, "Tip", root.transform, new Vector3(0f, 0.5f, 0f), Vector3.one * 0.2f, tip);
            ContentKit.Primitive(PrimitiveType.Cube, "FinA", root.transform, new Vector3(0f, -0.45f, 0f), new Vector3(0.6f, 0.25f, 0.04f), body);
            ContentKit.Primitive(PrimitiveType.Cube, "FinB", root.transform, new Vector3(0f, -0.45f, 0f), new Vector3(0.04f, 0.25f, 0.6f), body);

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.45f;
            trail.startWidth = 0.35f;
            trail.endWidth = 0.05f;
            trail.sharedMaterial = glow;
            trail.colorGradient = Fade(new Color(1f, 0.8f, 0.5f), new Color(0.5f, 0.5f, 0.5f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return Save(root, "Rocket");
        }

        static GameObject OilPrefab()
        {
            var oil = ContentKit.Lit("Oil", new Color(0.03f, 0.03f, 0.05f), null, null, 0.95f, 0.2f);
            var root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            root.name = "OilSlick";
            Object.DestroyImmediate(root.GetComponent<Collider>());
            root.transform.localScale = new Vector3(5.5f, 0.02f, 5.5f);
            root.GetComponent<MeshRenderer>().sharedMaterial = oil;
            root.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return Save(root, "OilSlick");
        }

        static GameObject CaltropsPrefab()
        {
            var steel = ContentKit.Lit("Caltrop", new Color(0.55f, 0.55f, 0.58f), null, null, 0.6f, 0.8f);
            var root = new GameObject("Caltrops");
            root.transform.localScale = new Vector3(4f, 0.02f, 4f);
            var rng = new System.Random(7);
            for (int i = 0; i < 26; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)rng.NextDouble()) * 0.45f;
                var spike = ContentKit.Primitive(PrimitiveType.Cube, "Spike", root.transform,
                    new Vector3(Mathf.Cos(a) * r, 6f, Mathf.Sin(a) * r), new Vector3(0.05f, 12f, 0.05f), steel);
                spike.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return Save(root, "Caltrops");
        }

        [MenuItem("Tools/Racing/Build Everything")]
        public static void BuildEverything()
        {
            CarLabBuilder.Build();
            Build();
            JunctionBuilder.Build();
            MenuSceneBuilder.Build();
            ProjectSetup.Apply();
            Debug.Log("RaceContentBuilder: everything built.");
        }
    }
}
