using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.InputSystem;

namespace Racing.Tests
{
    /// <summary>
    /// The brief asks for every action, menus included, on both keyboard and gamepad.
    /// This holds the controls asset to that.
    /// </summary>
    public class ControlsTests
    {
        const string ControlsPath = "Assets/Game/Input/GameControls.inputactions";
        static readonly string[] Schemes = { "Keyboard", "Gamepad" };

        // Pointer actions exist for mouse users only; gamepads navigate instead.
        static readonly HashSet<string> MouseOnly = new() { "UI/Point", "UI/Click" };

        static InputActionAsset Load()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            Assert.That(asset, Is.Not.Null, ControlsPath);
            return asset;
        }

        [Test]
        public void Controls_HaveDrivingAndUiMaps()
        {
            var asset = Load();
            Assert.That(asset.FindActionMap("Driving"), Is.Not.Null);
            Assert.That(asset.FindActionMap("UI"), Is.Not.Null);
        }

        [Test]
        public void Controls_HaveKeyboardAndGamepadSchemes()
        {
            var asset = Load();
            foreach (var scheme in Schemes)
                Assert.That(asset.FindControlSchemeIndex(scheme), Is.GreaterThanOrEqualTo(0), scheme);
        }

        [Test]
        public void Controls_EveryActionIsBoundOnEveryScheme()
        {
            var missing = new List<string>();

            foreach (var map in Load().actionMaps)
            foreach (var action in map.actions)
            foreach (var scheme in Schemes)
            {
                var id = $"{map.name}/{action.name}";
                if (scheme == "Gamepad" && MouseOnly.Contains(id)) continue;

                bool bound = action.bindings.Any(b =>
                    !b.isComposite &&
                    !string.IsNullOrEmpty(b.groups) &&
                    b.groups.Split(InputBinding.Separator).Contains(scheme));

                if (!bound) missing.Add($"{id} on {scheme}");
            }

            CollectionAssert.IsEmpty(missing);
        }

        [Test]
        public void Controls_AreTheProjectWideActions()
        {
            Assert.That(InputSystem.actions, Is.EqualTo(Load()));
        }
    }
}
