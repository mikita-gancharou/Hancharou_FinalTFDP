using System;
using Racing.Data;
using Racing.Driving;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Racing.Tests
{
    /// <summary>
    /// One car on a flat 3 × 4 km slab in a physics scene of its own. Physics is stepped by
    /// hand, so a minute of driving runs in a fraction of a second and every run is repeatable.
    /// </summary>
    public sealed class HandlingBench : IDisposable
    {
        public const float StepSeconds = 1f / 60f;

        static int count;

        readonly Scene scene;
        readonly PhysicsScene physics;
        float lastYaw;

        public CarController Car { get; }
        public ScriptedDriver Driver { get; } = new();
        public float Time { get; private set; }

        /// <summary>Yaw turned since <see cref="MarkYaw"/>, degrees, keeps counting past 180.</summary>
        public float YawSinceMark { get; private set; }

        public float Kmh => Car.Body.linearVelocity.magnitude * 3.6f;
        public Vector3 Position => Car.Body.position;
        public bool Broken { get; private set; }

        public HandlingBench(string chassis, string surface = "Asphalt", string assists = null)
        {
            scene = SceneManager.CreateScene($"Bench_{chassis}_{count++}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, 1500f);
            ground.transform.localScale = new Vector3(3000f, 1f, 4000f);
            ground.AddComponent<SurfaceTag>().surface = Load<SurfaceDefinition>($"Assets/Game/Data/Surfaces/{surface}.asset");

            var prefab = Load<GameObject>($"Assets/Game/Prefabs/Cars/{chassis}.prefab");
            Car = Object.Instantiate(prefab, new Vector3(0f, 1.5f, 0f), Quaternion.identity).GetComponent<CarController>();
            Car.ExternalStepping = true;
            Car.Driver = Driver;
            Car.assists = assists == null ? null : Load<AssistProfile>($"Assets/Game/Data/Assists/{assists}.asset");

            SceneManager.SetActiveScene(previous);
            MarkYaw();
        }

        public void MarkYaw()
        {
            YawSinceMark = 0f;
            lastYaw = Car.transform.eulerAngles.y;
        }

        /// <summary>Drives for up to <paramref name="seconds"/>, stopping early once <paramref name="until"/> holds.</summary>
        public void Run(float seconds, Func<HandlingBench, DriverCommands> policy, Func<HandlingBench, bool> until = null)
        {
            float end = Time + seconds;
            while (Time < end && !Broken)
            {
                Driver.Commands = policy(this);
                Car.Step(StepSeconds);
                physics.Simulate(StepSeconds);
                Time += StepSeconds;

                float yaw = Car.Body.rotation.eulerAngles.y;
                YawSinceMark += Mathf.DeltaAngle(lastYaw, yaw);
                lastYaw = yaw;

                Vector3 v = Car.Body.linearVelocity;
                if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || v.sqrMagnitude > 1e6f)
                    Broken = true;

                if (until != null && until(this))
                    return;
            }
        }

        /// <summary>Lets the car drop onto its springs and come to rest.</summary>
        public void Settle(float seconds = 2f) => Run(seconds, _ => default);

        public void Dispose()
        {
            if (scene.IsValid() && scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
        }

        static T Load<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                throw new InvalidOperationException($"{path} not found. Run Tools > Racing > Build CarLab.");
            return asset;
#else
            throw new NotSupportedException("The handling bench loads assets and only runs in the editor.");
#endif
        }
    }
}
