using NUnit.Framework;
using Racing.Data;
using UnityEditor;
using UnityEngine;

namespace Racing.Tests
{
    public class DataTests
    {
        static T Make<T>() where T : ScriptableObject => ScriptableObject.CreateInstance<T>();

        [Test]
        public void CarStats_Defaults_HaveNoProblems()
        {
            var stats = Make<CarStats>();
            CollectionAssert.IsEmpty(stats.GetProblems());
            Object.DestroyImmediate(stats);
        }

        [Test]
        public void CarStats_GearRatioNotFalling_IsReported()
        {
            var stats = Make<CarStats>();
            stats.gearRatios = new[] { 3.5f, 2.2f, 2.2f };

            var problems = stats.GetProblems();

            Assert.That(problems, Has.Some.Contains("Gear 3"));
            Object.DestroyImmediate(stats);
        }

        [Test]
        public void CarStats_MaxRpmBelowIdle_IsReported()
        {
            var stats = Make<CarStats>();
            stats.idleRpm = 8000f;

            Assert.That(stats.GetProblems(), Has.Some.Contains("maxRpm"));
            Object.DestroyImmediate(stats);
        }

        [Test]
        public void CarStats_EveryAssetInProject_HasNoProblems()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(CarStats)))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var stats = AssetDatabase.LoadAssetAtPath<CarStats>(path);
                CollectionAssert.IsEmpty(stats.GetProblems(), path);
            }
        }

        [Test]
        public void ArmorKit_TotalMass_SumsAllZones()
        {
            var kit = Make<ArmorKit>();
            kit.zones = new[]
            {
                new ZoneArmor { zone = ArmorZone.Front, mass = 50f },
                new ZoneArmor { zone = ArmorZone.Rear, mass = 20f },
            };

            Assert.That(kit.TotalMass, Is.EqualTo(70f));
            Object.DestroyImmediate(kit);
        }

        [Test]
        public void ItemDefinition_DropWeight_NeverNegative()
        {
            var item = Make<ItemDefinition>();
            item.dropWeightByPosition = AnimationCurve.Linear(0f, -1f, 1f, 1f);

            Assert.That(item.DropWeight(0f), Is.EqualTo(0f));
            Assert.That(item.DropWeight(1f), Is.EqualTo(1f));
            Assert.That(item.DropWeight(5f), Is.EqualTo(1f), "positions past last are clamped");
            Object.DestroyImmediate(item);
        }
    }
}
