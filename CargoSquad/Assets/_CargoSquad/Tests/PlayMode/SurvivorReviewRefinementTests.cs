#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Combat;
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
    public sealed class SurvivorReviewRefinementTests
    {
        [UnityTest]
        public IEnumerator ReviewRefinementsFromTheGameplayCamera()
        {
            const string marker = "Temp/CharacterArt/refinement-review-capture";
            string mode = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "";
            bool before = mode == "Before";
            bool medicOnly = mode == "MedicParticles";
            bool finalOnly = mode == "Final" || medicOnly;
            string folder = Path.GetFullPath(finalOnly
                ? "../ArtSource/Characters/Reviews/FinalVFX" : "../ArtSource/Characters/Reviews/Refinements");
            if (mode.Length > 0) Directory.CreateDirectory(folder);
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var focus = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int frameRate = Time.captureFramerate;
            Keyboard keyboard = null;
            Mouse mouse = null;
            Action input = null;
            NavyReviewFrameObserver observer = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                foreach (var item in new[] {
                    (scene: "FieldMedic_Review", role: "Medic", frames: 151),
                    (scene: "HeavySoldier_Review", role: "Heavy", frames: 105),
                    (scene: "NavySoldier_Review", role: "Navy", frames: 355),
                    (scene: "Scout_Recon_Review", role: "Scout", frames: 90)
                })
                {
                    if (medicOnly && item.role != "Medic") continue;
                    if (finalOnly && item.role != "Medic" && item.role != "Navy") continue;
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/" + item.scene + ".unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                    var visual = preview.Scout;
                    var camera = preview.View;
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.1f));
                    var heavy = item.role == "Heavy" ? visual.GetComponentInParent<PlayerWeapon>() : null;
                    var scout = preview.GetComponent<ScoutReviewBurstWeapon>();
                    var scanner = preview.GetComponent<ScoutCargoScanner>();
                    var rifle = preview.GetComponent<NavySoldierReviewInput>();
                    var medic = visual.GetComponent<MedicReviewSupport>();
                    var effects = visual.GetComponent<ReviewAbilityEffects>();
                    var bash = heavy ? heavy.GetComponent<CharacterAbility>() : null;
                    int initialAmmo = heavy ? heavy.Magazine : 0;
                    int frame = 0, firstShotAt = -1, holdShots = 0, shots = 0;
                    bool sawScanner = false, sawBash = false, sawBashEnd = false, sawSupport = false, sawGlow = false;
                    float medicWidth = 0, medicRange = 0, scoutWidth = 0, scoutRange = 0;
                    float heavyFlashOffset = 0;
                    bool sawMotes = false, sawTail = false;
                    int poweredFrames = 0;
                    float medicBefore = 100f, medicAfter = 0f;
                    var weaponRenderers = visual.GetComponent<SurvivorVisual>()
                        ?.Weapon.GetComponentsInChildren<Renderer>();
                    var initialRifleMaterial = item.role == "Navy" ? weaponRenderers.First(r => r.sharedMaterial).sharedMaterial : null;
                    var rifleMaterials = item.role == "Navy" ? weaponRenderers.Select(r => r.sharedMaterials).ToArray() : null;
                    input = () =>
                    {
                        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                        keyboard.MakeCurrent();
                        mouse.MakeCurrent();
                        bool q = frame == 24;
                        var keys = q ? new KeyboardState(Key.Q) : finalOnly && medic && frame >= 5 && frame < 24
                            ? new KeyboardState(Key.D, Key.LeftShift) : default;
                        InputState.Change(keyboard, keys);
                        Vector2 cursor = camera.WorldToScreenPoint(visual.transform.position + Vector3.up * 1.1f + Vector3.right * 3f);
                        bool left = item.role == "Heavy" ? frame >= 58 && frame < 69 :
                            item.role == "Scout" ? frame == 44 :
                            item.role == "Medic" ? frame >= 60 && frame < 125 || frame == 132 :
                            frame >= 48 && frame < 72;
                        bool aim = item.role != "Navy" && frame >= 38;
                        InputState.Change(mouse, new MouseState { position = cursor, buttons = (ushort)((left ? 1 : 0) | (aim ? 2 : 0)) });
                    };
                    InputSystem.onAfterUpdate += input;
                    observer = visual.gameObject.AddComponent<NavyReviewFrameObserver>();
                    observer.Sample = () =>
                    {
                        int fired = heavy ? initialAmmo - heavy.Magazine : scout ? scout.Shots : rifle.Shots;
                        if (fired > shots && firstShotAt < 0)
                        {
                            firstShotAt = frame;
                            if (heavy)
                            {
                                var emitter = visual.MuzzlePoint.GetComponentInChildren<TacticalShotgunFlash>();
                                Assert.IsNotNull(emitter);
                                var flash = emitter.transform.Find("Flash").GetComponent<ParticleSystem>();
                                var particles = new ParticleSystem.Particle[8];
                                int count = flash.GetParticles(particles);
                                Assert.Greater(count, 0);
                                heavyFlashOffset = particles.Take(count).Min(p =>
                                    Vector3.Dot(p.position - visual.MuzzlePoint.position, visual.MuzzlePoint.forward));
                            }
                        }
                        shots = fired;
                        if (frame == 124) holdShots = shots;
                        var strokes = effects.GetComponentsInChildren<LineRenderer>().Where(l => l.enabled && l.name.StartsWith("Ability stroke ", StringComparison.Ordinal)).ToArray();
                        if (bash)
                        {
                            sawBash |= bash.IsCharging && strokes.Length == 4;
                            sawBashEnd |= !bash.IsCharging && strokes.Length == 5;
                        }
                        if (medic)
                        {
                            var motes = effects.transform.Find("Stamina energy motes");
                            bool motesActive = motes && motes.GetComponent<ParticleSystem>().particleCount > 0;
                            sawMotes |= motesActive;
                            sawSupport |= motesActive && medic.CooldownRemaining > 0f;
                            if (!before) Assert.IsEmpty(strokes, "Medic restore should have no rings or floating symbol.");
                            if (frame == 23) medicBefore = medic.Stamina;
                            if (frame == 25) medicAfter = medic.Stamina;
                            var cone = rifle.GetComponentsInChildren<AimingConeIndicator>().FirstOrDefault();
                            if (cone)
                                ReadCone(cone, ref medicWidth, ref medicRange);
                        }
                        if (scout)
                        {
                            sawScanner |= scanner.Active && scanner.DirectionTarget && strokes.Length == 5;
                            ReadCone(scout.Cone, ref scoutWidth, ref scoutRange);
                        }
                        if (item.role == "Navy")
                        {
                            bool glowing = weaponRenderers.Any(r => r.sharedMaterial != initialRifleMaterial &&
                                r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled("_EMISSION"));
                            if (rifle.Unlimited)
                            {
                                sawGlow |= glowing;
                                poweredFrames += glowing ? 1 : 0;
                                if (finalOnly) Assert.IsTrue(glowing, "Glow must remain active for the full unlimited-ammo window.");
                            }
                            else if (sawGlow) sawTail |= glowing;
                        }
                        if (finalOnly)
                        {
                            if (item.role == "Medic" && frame == 37)
                                Capture(camera, visual, folder, mode, "Medic_Stamina", 1.65f, 0f, false);
                            if (item.role == "Navy" && frame == 51)
                                Capture(camera, visual, folder, mode, "Navy_Rifle_Glow", 1.12f, .18f, false);
                        }
                        else if (mode.Length > 0)
                        {
                            if (item.role == "Heavy" && frame == firstShotAt + 2 && firstShotAt >= 0)
                                Capture(camera, visual, folder, mode, "Heavy_Fire", 1.44f, 0f, true);
                            if (item.role == "Heavy" && frame == 29)
                                Capture(camera, visual, folder, mode, "Heavy_Bash", 1.8f, 0f, false);
                            if (item.role == "Medic" && frame == 39)
                                Capture(camera, visual, folder, mode, "Medic_Restore", 1.65f, 0f, false);
                            if (item.role == "Medic" && frame == firstShotAt + 2 && firstShotAt >= 0)
                                Capture(camera, visual, folder, mode, "Medic_Fire", 2.8f, 1.5f, false);
                            if (item.role == "Navy" && frame == 42)
                                Capture(camera, visual, folder, mode, "Navy_Ammo", 1.14f, .25f, false);
                            if (item.role == "Scout" && frame == firstShotAt + 2 && firstShotAt >= 0)
                                Capture(camera, visual, folder, mode, "Scout_Fire", 3.3f, 2f, false);
                        }
                        frame++;
                    };
                    for (int tick = 0; tick < item.frames; tick++) yield return null;
                    if (!before)
                    {
                        if (medic)
                        {
                            Assert.IsTrue(sawSupport);
                            Assert.AreEqual(1, holdShots, "A held trigger is a single Medic shot");
                            Assert.AreEqual(2, shots, "A second click fires the next round");
                            Assert.That(medicWidth, Is.EqualTo(45f).Within(.1f));
                            Assert.That(medicRange, Is.EqualTo(4f).Within(.01f));
                            if (finalOnly)
                            {
                                Assert.IsTrue(sawMotes);
                                Assert.Less(medicBefore, 99f);
                                Assert.AreEqual(medic.Maximum, medicAfter);
                                Assert.IsFalse(effects.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled && line.name.StartsWith("Ability stroke ", StringComparison.Ordinal)));
                                Assert.AreEqual(0, effects.transform.Find("Stamina energy motes").GetComponent<ParticleSystem>().particleCount);
                                Debug.Log("Medic restored stamina and emitted only upward motes, which cleared after the burst.");
                            }
                        }
                        if (heavy)
                        {
                            Assert.IsTrue(sawBash && sawBashEnd);
                            Assert.AreEqual(1, shots);
                            Assert.Greater(heavyFlashOffset, .075f);
                        }
                        if (item.role == "Navy")
                        {
                            Assert.IsTrue(sawGlow);
                            Assert.IsFalse(rifle.Unlimited);
                            Assert.AreSame(initialRifleMaterial, weaponRenderers.First(r => r.sharedMaterial).sharedMaterial);
                            Assert.Greater(rifle.Shots, 2);
                            if (finalOnly)
                            {
                                Assert.That(poweredFrames, Is.InRange(298, 302));
                                Assert.IsTrue(sawTail, "Natural expiry should play the glow fade.");
                                for (int i = 0; i < weaponRenderers.Length; i++)
                                    CollectionAssert.AreEqual(rifleMaterials[i], weaponRenderers[i].sharedMaterials);
                                Assert.IsFalse(rifle.GetComponentsInChildren<LineRenderer>().Any(line =>
                                    line.name.StartsWith("Unlimited ammo") && line.enabled));
                                Debug.Log($"Navy rifle powered for {poweredFrames} frames. Expiry fade played and every original material returned.");
                            }
                        }
                        if (scout)
                        {
                            Assert.IsTrue(sawScanner);
                            Assert.AreEqual(3, shots);
                            Assert.That(scoutWidth, Is.EqualTo(20f).Within(.1f));
                            Assert.That(scoutRange, Is.EqualTo(4.5f).Within(.01f));
                        }
                    }
                    Debug.Log($"{item.role}: shots={shots}, held={holdShots}, muzzle offset={heavyFlashOffset:F3}, " +
                        $"cone={medicWidth + scoutWidth:F0} degrees / {medicRange + scoutRange:F1} m, Navy glow={sawGlow}.");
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
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = focus;
                Time.captureFramerate = frameRate;
            }
        }

        static void ReadCone(AimingConeIndicator cone, ref float width, ref float range)
        {
            if (!cone.Visible) return;
            Vector3[] points = cone.GetComponent<MeshFilter>().sharedMesh.vertices;
            width = Vector3.Angle(points[1], points[points.Length - 1]);
            range = points[1].magnitude;
        }

        static void Capture(Camera camera, ScoutReconVisual visual, string folder, string mode, string label,
            float size, float forward, bool isolate)
        {
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var oldPosition = camera.transform.position;
            float oldSize = camera.orthographicSize;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            var lines = isolate ? Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .Where(line => !line.forceRenderingOff).ToArray() : Array.Empty<LineRenderer>();
            try
            {
                camera.orthographicSize = size;
                camera.transform.position = visual.transform.position + Vector3.up * .85f + Vector3.right * forward -
                    camera.transform.forward * 8f;
                camera.targetTexture = target;
                foreach (var line in lines) line.forceRenderingOff = true;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                File.WriteAllBytes(Path.Combine(folder, label + "_" + mode + ".png"), image.EncodeToPNG());
            }
            finally
            {
                foreach (var line in lines) line.forceRenderingOff = false;
                camera.orthographicSize = oldSize;
                camera.transform.position = oldPosition;
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
