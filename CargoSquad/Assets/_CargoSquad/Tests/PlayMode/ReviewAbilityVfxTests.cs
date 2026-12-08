#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Player;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class ReviewAbilityVfxTests
    {
        [UnityTest]
        public IEnumerator FourReviewAbilitiesHaveDistinctCues()
        {
            var settings = InputSystem.settings;
            var oldBackground = settings.backgroundBehavior;
            var oldFocus = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldRate = Time.captureFramerate;
            Keyboard keyboard = null;
            Mouse mouse = null;
            Action input = null;
            NavyReviewFrameObserver observer = null;
            bool record = File.Exists("Temp/CharacterArt/review-ability-record");
            string folder = Path.GetFullPath("../ArtSource/Characters/Reviews/AbilityVFX");
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                foreach (var item in new[] {
                    (scene: "HeavySoldier_Review", name: "Heavy", frames: 65),
                    (scene: "Scout_Recon_Review", name: "Scout", frames: 340),
                    (scene: "FieldMedic_Review", name: "Medic", frames: 110),
                    (scene: "NavySoldier_Review", name: "Navy", frames: 360)
                })
                {
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/" + item.scene + ".unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                    var visual = preview.Scout;
                    var camera = preview.View;
                    var effects = visual.GetComponent<ReviewAbilityEffects>();
                    var bash = visual.GetComponentInParent<CharacterAbility>();
                    var scanner = preview.GetComponent<ScoutCargoScanner>();
                    var medic = visual.GetComponent<MedicReviewSupport>();
                    var rifle = preview.GetComponent<NavySoldierReviewInput>();
                    var rifleAccent = rifle ? rifle.GetComponentsInChildren<LineRenderer>().Single(l => l.name == "Unlimited ammo accent") : null;
                    Assert.IsNotNull(effects, item.name);
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.1f));
                    int frame = 0, starts = 0, endings = 0, captureAt = -1;
                    bool previousPulse = false, previousEnd = false, sawHud = false, sawIcon = false, sawActive = false;
                    float staminaBefore = 100f, staminaAfter = 0f;
                    int magazineBefore = rifle ? rifle.Magazine : 0;
                    input = () =>
                    {
                        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                        keyboard.MakeCurrent();
                        mouse.MakeCurrent();
                        bool q = frame == 24 || frame == 36;
                        var keys = q ? new KeyboardState(Key.Q) :
                            medic && frame >= 5 && frame < 24 ? new KeyboardState(Key.D, Key.LeftShift) : default;
                        InputState.Change(keyboard, keys);
                        Vector2 point = camera.WorldToScreenPoint(visual.transform.position + Vector3.up * 1.12f + Vector3.right * 3f);
                        bool fire = item.name == "Navy" && (frame >= 44 && frame < 80 || frame >= 335 && frame < 345);
                        InputState.Change(mouse, new MouseState { position = point, buttons = (ushort)(fire ? 3 : 0) });
                    };
                    InputSystem.onAfterUpdate += input;
                    observer = visual.gameObject.AddComponent<NavyReviewFrameObserver>();
                    observer.Sample = () =>
                    {
                        var strokes = effects.GetComponentsInChildren<LineRenderer>().Where(l => l.enabled && l.name.StartsWith("Ability stroke ", StringComparison.Ordinal)).ToArray();
                        var motes = medic ? effects.transform.Find("Stamina energy motes") : null;
                        bool visible = medic ? motes && motes.GetComponent<ParticleSystem>().particleCount > 0 : strokes.Length > 0;
                        if (medic) Assert.IsEmpty(strokes, "Medic restore uses particles only.");
                        bool ending = bash ? visible && !bash.IsCharging : rifle && !medic && visible && !rifle.Unlimited;
                        bool activeCue = visible && !ending;
                        if (activeCue && !previousPulse)
                        {
                            starts++;
                            captureAt = frame + (bash ? 6 : 11);
                        }
                        if (ending && !previousEnd) endings++;
                        previousPulse = activeCue;
                        previousEnd = ending;
                        if (scanner && scanner.Active)
                        {
                            sawHud |= scanner.DirectionTarget && scanner.HudDirection.sqrMagnitude > .9f;
                            sawIcon |= scanner.VisibleIcon(0)?.name == "HEAL";
                        }
                        if (medic)
                        {
                            if (frame == 23) staminaBefore = medic.Stamina;
                            if (frame == 25) staminaAfter = medic.Stamina;
                            Assert.IsFalse(rifle.Unlimited);
                        }
                        if (rifle && !medic && rifle.Unlimited)
                        {
                            sawActive |= rifleAccent.enabled && rifleAccent.startColor.a > 0f;
                            Assert.AreEqual(magazineBefore, rifle.Magazine, "Navy unlimited ammo");
                        }
                        if (record && frame == captureAt && item.name != "Navy")
                        {
                            Directory.CreateDirectory(folder);
                            Capture(camera, item.name == "Scout" ? 3.5f : 1.75f,
                                Path.Combine(folder, item.name + "_Ability_45.png"));
                        }
                        frame++;
                    };
                    for (int tick = 0; tick < item.frames; tick++) yield return null;

                    Assert.AreEqual(1, starts, item.name + " activation");
                    Assert.AreEqual(item.name == "Heavy" || item.name == "Navy" ? 1 : 0, endings, item.name + " ending");
                    Assert.IsFalse(effects.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled), item.name + " cleanup");
                    if (bash) Assert.IsNotNull(effects.transform.Find("Bash dust pool"));
                    if (scanner)
                    {
                        Assert.IsTrue(sawHud && sawIcon, "Scout HUD arc and HEAL icon remain available during the pulse");
                        Assert.IsFalse(scanner.Active);
                    }
                    if (medic)
                    {
                        Assert.Less(staminaBefore, 99f);
                        Assert.AreEqual(medic.Maximum, staminaAfter);
                    }
                    if (item.name == "Navy")
                    {
                        Assert.IsTrue(sawActive);
                        Assert.IsFalse(rifle.Unlimited || rifleAccent.enabled);
                        Assert.Greater(rifle.Shots, 2);
                        Assert.Less(rifle.Magazine, magazineBefore, "Magazine use resumes after expiry");
                    }
                    Debug.Log($"{item.name}: {starts} activation cue, {endings} ending cue; visual cleaned up.");
                    InputSystem.onAfterUpdate -= input;
                    input = null;
                    Object.Destroy(observer);
                    observer = null;
                }
            }
            finally
            {
                if (input != null) InputSystem.onAfterUpdate -= input;
                if (observer) Object.Destroy(observer);
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                oldKeyboard?.MakeCurrent();
                oldMouse?.MakeCurrent();
                settings.backgroundBehavior = oldBackground;
                settings.editorInputBehaviorInPlayMode = oldFocus;
                Time.captureFramerate = oldRate;
            }
        }

        static void Capture(Camera camera, float size, string path)
        {
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            float oldSize = camera.orthographicSize;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = size;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.orthographicSize = oldSize;
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
