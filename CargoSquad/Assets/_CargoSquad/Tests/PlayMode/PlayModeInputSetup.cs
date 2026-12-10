#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace CargoSquad.Tests
{
    internal static class MissionResultTestSupport
    {
        // Legacy mechanics tests continue simulating after terminal states. Result UI/pause is covered separately.
        public static void KeepSimulationRunning()
        {
            foreach (var panel in UnityEngine.Object.FindObjectsByType<CargoSquad.UI.MissionResultPanel>(UnityEngine.FindObjectsSortMode.None))
                panel.enabled = false;
        }
    }
    // The editor has no focused Game view in batch mode. Send simulated input to gameplay consistently.
    [SetUpFixture]
    public sealed class PlayModeInputSetup
    {
        private InputSettings.EditorInputBehaviorInPlayMode input;
        private InputSettings.BackgroundBehavior background;
        private readonly System.Collections.Generic.List<InputDevice> nativeDevices = new System.Collections.Generic.List<InputDevice>();
        [OneTimeSetUp]
        public void SetUp()
        {
            CargoSquad.Bunker.BunkerRepository.FilePathOverride=System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath,"CargoSquad-tests-"+System.Guid.NewGuid().ToString("N")+".json");
            input = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            // Native HID reports can steal Gamepad.current from a simulated pad even when neutral.
            // Mute hardware only inside this Editor run, then restore it; never modify OS devices.
            foreach (var device in InputSystem.devices)
                if (device.native && device.enabled) { nativeDevices.Add(device); InputSystem.DisableDevice(device); }
        }
        [OneTimeTearDown]
        public void TearDown()
        {
            InputSystem.settings.editorInputBehaviorInPlayMode = input;
            InputSystem.settings.backgroundBehavior = background;
            foreach (var device in nativeDevices) if (device.added) InputSystem.EnableDevice(device);
            nativeDevices.Clear();
        }
    }
}
#endif
