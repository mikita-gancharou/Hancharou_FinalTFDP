using System.Collections;
using NUnit.Framework;
using Racing.Audio;
using Racing.Data;
using Racing.Driving;
using UnityEngine;
using UnityEngine.TestTools;

namespace Racing.Tests
{
    /// <summary>Item effects on a real car with its own physics loop.</summary>
    public sealed class ItemTests
    {
        /// <summary>16:43 playtest: a nitrous bottle carried a car into the chicane with the brake fully on.</summary>
        [UnityTest]
        public IEnumerator NitrousBottle_BrakeEndsTheBurst()
        {
#if UNITY_EDITOR
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, 300f);
            ground.transform.localScale = new Vector3(60f, 1f, 800f);
            ground.AddComponent<SurfaceTag>().surface = UnityEditor.AssetDatabase.LoadAssetAtPath<SurfaceDefinition>("Assets/Game/Data/Surfaces/Asphalt.asset");
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Cars/Stray.prefab");
            Assert.NotNull(prefab, "Stray prefab");
            var car = Object.Instantiate(prefab, new Vector3(0f, 1.5f, 0f), Quaternion.identity).GetComponent<CarController>();
            var driver = new ScriptedDriver();
            car.Driver = driver;
            // The race adds the nitro to each car it spawns; the prefab has none.
            if (!car.TryGetComponent(out CarNitro nitro))
                nitro = car.gameObject.AddComponent<CarNitro>();
            try
            {
                driver.Commands = new DriverCommands { Throttle = 1f };
                for (int i = 0; i < 90; i++)
                    yield return new WaitForFixedUpdate();
                nitro.Burst(3f);
                for (int i = 0; i < 20; i++)
                    yield return new WaitForFixedUpdate();
                Assert.IsTrue(nitro.Bursting && nitro.Boosting, "the bottle pushes while the driver stays on the throttle");

                driver.Commands = new DriverCommands { Brake = 1f };
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.IsFalse(nitro.Bursting, "braking ends the burst");
                Assert.IsFalse(nitro.Boosting, "no push under braking");
            }
            finally
            {
                Object.Destroy(car.gameObject);
                Object.Destroy(ground);
            }
#else
            Assert.Ignore("Needs the editor's asset database.");
            yield break;
#endif
        }

        /// <summary>Dec 4: the nitro pushed in silence. The roar must come in with the push and die with it.</summary>
        [UnityTest]
        public IEnumerator Nitro_RoarsWhilePushing()
        {
#if UNITY_EDITOR
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, 300f);
            ground.transform.localScale = new Vector3(60f, 1f, 800f);
            ground.AddComponent<SurfaceTag>().surface = UnityEditor.AssetDatabase.LoadAssetAtPath<SurfaceDefinition>("Assets/Game/Data/Surfaces/Asphalt.asset");
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Cars/Stray.prefab");
            var car = Object.Instantiate(prefab, new Vector3(0f, 1.5f, 0f), Quaternion.identity).GetComponent<CarController>();
            var driver = new ScriptedDriver();
            car.Driver = driver;
            if (!car.TryGetComponent(out CarNitro nitro))
                nitro = car.gameObject.AddComponent<CarNitro>();
            var sound = car.gameObject.AddComponent<CarAudio>();
            sound.local = true;
            sound.nitroLoop = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Audio/Recorded/nitro_loop.ogg");
            Assert.NotNull(sound.nitroLoop, "nitro_loop.ogg");
            try
            {
                driver.Commands = new DriverCommands { Throttle = 1f };
                for (int i = 0; i < 90; i++)
                    yield return new WaitForFixedUpdate();
                Assert.AreEqual(0f, sound.NitroVolume, "silent before the push");

                nitro.Burst(3f);
                // Game time, not frames: a batch-mode frame can be shorter than a physics step.
                float heard = Time.time + 0.3f;
                while (Time.time < heard)
                    yield return null;
                Assert.IsTrue(nitro.Boosting, "the bottle pushes");
                Assert.Greater(sound.NitroVolume, 0.3f, "the push is heard");

                driver.Commands = new DriverCommands { Brake = 1f };
                float until = Time.time + 1f;
                while (Time.time < until)
                    yield return null;
                Assert.IsFalse(nitro.Boosting);
                Assert.AreEqual(0f, sound.NitroVolume, "the roar dies with the push");
            }
            finally
            {
                Object.Destroy(car.gameObject);
                Object.Destroy(ground);
            }
#else
            Assert.Ignore("Needs the editor's asset database.");
            yield break;
#endif
        }
    }
}
