using System.Linq;
using NUnit.Framework;
using Racing.Data;
using Racing.Driving;
using UnityEditor;
using UnityEngine;

namespace Racing.Tests
{
    public class CarAssetTests
    {
        static readonly string[] Chassis = { "Stray", "Outlaw", "Mule" };

        static CarController Prefab(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Prefabs/Cars/{name}.prefab")?.GetComponent<CarController>();

        [TestCaseSource(nameof(Chassis))]
        public void CarPrefab_IsRigged(string name)
        {
            var car = Prefab(name);
            Assert.That(car, Is.Not.Null, $"{name}.prefab with a CarController");
            Assert.That(car.stats, Is.Not.Null, "stats");
            Assert.That(car.defaultSurface, Is.Not.Null, "default surface");
            Assert.That(car.GetComponent<Rigidbody>(), Is.Not.Null);
            Assert.That(car.GetComponents<Collider>(), Is.Not.Empty, "body collider");

            Assert.That(car.wheels, Has.Length.EqualTo(4));
            foreach (var wheel in car.wheels)
            {
                Assert.That(wheel.anchor, Is.Not.Null);
                Assert.That(wheel.visual, Is.Not.Null);
                Assert.That(wheel.visual.parent, Is.EqualTo(wheel.anchor), "the visual moves in the anchor's space");
                Assert.That(wheel.anchor.GetComponentsInChildren<Collider>(), Is.Empty, "wheels must not collide: the ray is the wheel");
            }

            Assert.That(car.wheels.Count(w => w.axle == Axle.Front && w.left), Is.EqualTo(1));
            Assert.That(car.wheels.Count(w => w.axle == Axle.Front && !w.left), Is.EqualTo(1));
            Assert.That(car.wheels.Count(w => w.axle == Axle.Rear && w.left), Is.EqualTo(1));
            Assert.That(car.wheels.Count(w => w.axle == Axle.Rear && !w.left), Is.EqualTo(1));
        }

        [TestCaseSource(nameof(Chassis))]
        public void CarPrefab_BodyClearsTheGround_AtFullCompression(string name)
        {
            var car = Prefab(name);
            var stats = car.stats;
            float anchorY = car.wheels[0].anchor.localPosition.y;
            float lowestBody = car.GetComponents<BoxCollider>().Min(b => b.center.y - b.size.y * 0.5f);

            // Ground sits wheel radius plus the shortest spring below the anchor.
            float groundY = anchorY - (stats.restLength - stats.springTravel) - stats.wheelRadius;
            Assert.That(lowestBody - groundY, Is.GreaterThan(0.05f));
        }

        [Test]
        public void AssistProfiles_Exist_AndSimHasNoAids()
        {
            foreach (var profile in new[] { "Arcade", "Sport", "Sim" })
                Assert.That(AssetDatabase.LoadAssetAtPath<AssistProfile>($"Assets/Game/Data/Assists/{profile}.asset"), Is.Not.Null, profile);

            var sim = AssetDatabase.LoadAssetAtPath<AssistProfile>("Assets/Game/Data/Assists/Sim.asset");
            Assert.That(sim.stabilityControl + sim.tractionControl + sim.antiLockBrakes, Is.Zero);
        }

        [Test]
        public void Surfaces_Exist_WithSaneGrip()
        {
            foreach (var surface in new[] { "Asphalt", "Gravel", "Dirt", "Mud", "Water" })
            {
                var asset = AssetDatabase.LoadAssetAtPath<SurfaceDefinition>($"Assets/Game/Data/Surfaces/{surface}.asset");
                Assert.That(asset, Is.Not.Null, surface);
                Assert.That(asset.gripMultiplier, Is.InRange(0.2f, 1.5f), surface);
            }
        }

        [Test]
        public void MainMenu_OpensFirst_AndEveryScene_IsInTheBuild()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes.First(), Is.EqualTo("Assets/Game/Scenes/MainMenu.unity"));
            Assert.That(scenes, Does.Contain("Assets/Game/Scenes/Junction.unity"));
            Assert.That(scenes, Does.Contain("Assets/Game/Scenes/CarLab.unity"));
        }

        [Test]
        public void MenuFonts_LoadFromResources()
        {
            // Resources is what makes them ship in WebGL and desktop builds; UIKit falls back to
            // Unity's built-in font if they are missing.
            foreach (var name in new[] { "kenvector_future", "kenvector_future_thin" })
                Assert.That(Resources.Load<Font>(name), Is.Not.Null, name);
        }
    }
}
