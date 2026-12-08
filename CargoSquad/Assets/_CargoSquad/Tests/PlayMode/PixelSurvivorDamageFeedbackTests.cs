#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Combat;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class PixelSurvivorDamageFeedbackTests
    {
        [UnityTest]
        public IEnumerator FourReviewsShareTacticalDamageFeedback()
        {
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var focus = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            Keyboard keyboard = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                foreach (var item in new[] {
                    (scene: "HeavySoldier_Review", name: "Heavy"),
                    (scene: "FieldMedic_Review", name: "Medic"),
                    (scene: "Scout_Recon_Review", name: "Scout"),
                    (scene: "NavySoldier_Review", name: "Navy")
                })
                {
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/" + item.scene + ".unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    yield return null;

                    var hook = Object.FindFirstObjectByType<SurvivorDamageReviewHook>();
                    Assert.IsNotNull(hook, item.name);
                    var preview = hook.GetComponent<ScoutReconPreview>();
                    var visual = preview.Scout;
                    var health = hook.ReviewedHealth;
                    var feedback = visual.GetComponent<PixelSurvivorDamageFeedback>();
                    var camera = preview.View;
                    var warning = camera.GetComponent<LowHealthFeedback>();
                    Assert.IsNotNull(warning);
                    Assert.AreEqual(1, camera.GetComponents<LowHealthFeedback>().Length);
                    Assert.AreEqual(item.name == "Heavy", health == visual.GetComponentInParent<Health>());
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.1f));

                    var scanner = hook.GetComponent<ScoutCargoScanner>();
                    if (scanner)
                    {
                        keyboard.MakeCurrent();
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                        yield return null;
                        InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                        yield return null;
                        Assert.IsTrue(scanner.Active && scanner.DirectionTarget);
                    }

                    var meshes = visual.GetComponentsInChildren<Renderer>().Where(r => r.enabled &&
                        (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
                    var originals = meshes.Select(r => r.sharedMaterials).ToArray();
                    Vector3 point = visual.transform.position + Vector3.up * 1.03f + Vector3.right * .25f;
                    float amount = health.Maximum * .12f;
                    health.ApplyDamage(amount, point, Vector3.right);
                    var indicator = Object.FindObjectsByType<SurvivorDamageIndicator>(FindObjectsSortMode.None).Single();
                    Assert.IsTrue(indicator.enabled);
                    AssertHeading(indicator, camera, Vector3.right);
                    Assert.Greater(meshes.Count(r => r.sharedMaterials.Any(m => m && m.name.EndsWith("(Pixel Survivor Hit)"))), 1);
                    var pool = visual.transform.Find("Survivor contact particles").GetComponent<ParticleSystem>();
                    var sample = new ParticleSystem.Particle[24];
                    Assert.AreEqual(5, pool.GetParticles(sample));
                    Assert.Less(Vector3.Distance(sample[0].position, point + Vector3.right * .018f), .004f);
                    var originalRotation = camera.transform.rotation;
                    camera.transform.rotation = Quaternion.AngleAxis(40f, Vector3.up) * originalRotation;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    AssertHeading(indicator, camera, Vector3.right);
                    float lightKick = feedback.CameraKick.magnitude;
                    Assert.That(lightKick, Is.InRange(0f, .023f));
                    camera.transform.rotation = originalRotation;

                    health.ApplyDamage(amount, point, Vector3.right);
                    Assert.AreSame(indicator, Object.FindObjectsByType<SurvivorDamageIndicator>(FindObjectsSortMode.None).Single());
                    Assert.AreSame(pool, visual.transform.Find("Survivor contact particles").GetComponent<ParticleSystem>());
                    yield return new WaitForSecondsRealtime(.135f);
                    Assert.IsTrue(meshes.Any(r => r.sharedMaterials.Any(m => m && m.name.EndsWith("(Pixel Survivor Hit)"))),
                        "Flash variants should still be active after the previous 0.12-second lifetime.");
                    yield return new WaitForSecondsRealtime(.085f);
                    for (int i = 0; i < meshes.Length; i++)
                        CollectionAssert.AreEqual(originals[i], meshes[i].sharedMaterials);

                    health.ApplyDamageFrom(health.Maximum * .38f, Vector3.left, true);
                    AssertHeading(indicator, camera, Vector3.left);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Assert.Greater(feedback.CameraKick.magnitude, .025f);
                    Assert.Less(feedback.CameraKick.magnitude, .10f);
                    if (scanner) Assert.IsTrue(scanner.Active && scanner.DirectionTarget);
                    bool record = File.Exists("Temp/CharacterArt/survivor-damage-refinement-record");
                    if (record && (item.name == "Heavy" || item.name == "Scout"))
                    {
                        yield return new WaitForSecondsRealtime(.025f);
                        Capture(camera, visual, item.name, "Peak", false);
                        if (item.name == "Heavy")
                        {
                            Capture(camera, visual, item.name, "00", true);
                            for (int sampleIndex = 1; sampleIndex <= 4; sampleIndex++)
                            {
                                yield return new WaitForSecondsRealtime(.044f);
                                Capture(camera, visual, item.name, sampleIndex.ToString("00"), true);
                            }
                        }
                    }

                    yield return new WaitForSecondsRealtime(.70f);
                    Assert.IsFalse(indicator.enabled);
                    Assert.AreEqual(Vector2.zero, feedback.CameraKick);
                    Assert.AreEqual(0, pool.particleCount);
                    for (int i = 0; i < meshes.Length; i++)
                        CollectionAssert.AreEqual(originals[i], meshes[i].sharedMaterials);
                    Assert.Less(health.Current, health.Maximum * .50f);
                    Assert.Greater(warning.Intensity, .55f);
                    health.Restore(health.Maximum);
                    yield return new WaitForSecondsRealtime(.95f);
                    Assert.Less(warning.Intensity, .25f);
                    Debug.Log($"{item.name}: repeated hits reused one red arc and particle pool, materials restored, and low-health warning cleared on heal.");
                }
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                oldKeyboard?.MakeCurrent();
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = focus;
            }
        }

        [UnityTest]
        public IEnumerator ScoutDamageDoesNotStartOrExtendScanner()
        {
            var settings = InputSystem.settings;
            var oldBackground = settings.backgroundBehavior;
            var oldFocus = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            float oldScale = Time.timeScale;
            int oldFrameRate = Time.captureFramerate;
            Keyboard keyboard = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                keyboard.MakeCurrent();
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/Scout_Recon_Review.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;

                var hook = Object.FindFirstObjectByType<SurvivorDamageReviewHook>();
                var preview = hook.GetComponent<ScoutReconPreview>();
                var scanner = hook.GetComponent<ScoutCargoScanner>();
                var health = hook.ReviewedHealth;
                var feedback = preview.Scout.GetComponent<PixelSurvivorDamageFeedback>();
                var camera = preview.View;
                var ui = Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsSortMode.None);
                var gold = ui.Single(image => image.name == "Gold cargo direction");
                var icons = ui.Where(image => image.name == "Cargo resource icon").ToArray();
                var scanEffects = preview.Scout.GetComponent<ReviewAbilityEffects>();
                bool PulseVisible() => scanEffects.GetComponentsInChildren<LineRenderer>().Any(line =>
                    line.enabled && line.name.StartsWith("Ability stroke ", System.StringComparison.Ordinal));
                void AssertScannerOff()
                {
                    Assert.IsFalse(scanner.Active || gold.enabled || PulseVisible());
                    Assert.IsFalse(icons.Any(icon => icon.enabled));
                }
                float Timer(string name) => (float)typeof(ScoutCargoScanner).GetField(name,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(scanner);
                IEnumerator Press(Key key)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                IEnumerator Release()
                {
                    InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                    yield return null;
                }

                float initial = health.Current;
                yield return Press(Key.K);
                var red = Object.FindObjectsByType<SurvivorDamageIndicator>(FindObjectsSortMode.None).Single();
                Assert.IsTrue(red.enabled);
                Assert.That(health.Current, Is.EqualTo(initial - health.Maximum * .12f).Within(.01f));
                float lightKick = feedback.CameraKick.magnitude;
                AssertScannerOff();
                yield return Release();

                yield return Press(Key.L);
                Assert.That(health.Current, Is.EqualTo(initial - health.Maximum * .50f).Within(.01f));
                AssertHeading(red, camera, Vector3.left);
                Assert.IsTrue(red.enabled);
                Assert.Greater(feedback.CameraKick.magnitude, lightKick);
                AssertScannerOff();
                if (File.Exists("Temp/CharacterArt/scout-damage-only-record"))
                    Capture(camera, preview.Scout, "Scout", "DamageOnly", false);
                Assert.AreEqual(0f, Timer("ends"));
                Assert.AreEqual(0f, Timer("readyAt"));
                yield return Release();

                Time.timeScale = 3f;
                float pressedAt = Time.time;
                yield return Press(Key.Q);
                Assert.IsTrue(scanner.Active && gold.enabled, "Q should show the scanner HUD.");
                float ends = Timer("ends"), ready = Timer("readyAt");
                Assert.That(ends - pressedAt, Is.InRange(5f, 5.09f));
                Assert.That(ready - ends, Is.EqualTo(10f).Within(.001f));
                yield return Release();
                yield return new WaitForEndOfFrame();
                Assert.IsTrue(PulseVisible(), "The world pulse should render after the scanner LateUpdate.");

                yield return new WaitForSeconds(.85f);
                Assert.IsFalse(PulseVisible(), "The initial gold pulse has already faded.");
                yield return Press(Key.K);
                Assert.IsTrue(scanner.Active && gold.enabled && red.enabled, "An active scan should coexist with red damage feedback.");
                Assert.IsFalse(PulseVisible(), "Damage must not start a new gold pulse.");
                Assert.AreEqual(ends, Timer("ends"));
                Assert.AreEqual(ready, Timer("readyAt"));
                Assert.AreSame(red, Object.FindObjectsByType<SurvivorDamageIndicator>(FindObjectsSortMode.None).Single());
                yield return Release();

                while (Time.time < ends - .09f) yield return null;
                Assert.IsTrue(scanner.Active, "The scan should still be active just before its deadline.");
                while (Time.time < ends + .05f) yield return null;
                AssertScannerOff();
                yield return Press(Key.Q);
                AssertScannerOff();
                Assert.AreEqual(ready, Timer("readyAt"));
                yield return Release();

                while (Time.time < ready + .04f) yield return null;
                yield return Press(Key.Q);
                Assert.IsTrue(scanner.Active && gold.enabled, "Q should be available again after the cooldown.");
                Debug.Log("Scout K and L did not start the scanner. Damage during Q did not reset the pulse or timers; the 5 s scan and 15 s cooldown elapsed normally.");
            }
            finally
            {
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                oldKeyboard?.MakeCurrent();
                settings.backgroundBehavior = oldBackground;
                settings.editorInputBehaviorInPlayMode = oldFocus;
                Time.timeScale = oldScale;
                Time.captureFramerate = oldFrameRate;
            }
        }

        static void AssertHeading(SurvivorDamageIndicator indicator, Camera camera, Vector3 source)
        {
            Vector2 screen = new Vector2(Vector3.Dot(source, camera.transform.right), Vector3.Dot(source, camera.transform.up));
            Assert.That(Vector2.Angle(indicator.Direction, screen), Is.LessThan(.2f));
        }

        static void Capture(Camera camera, ScoutReconVisual visual, string name, string phase, bool timing)
        {
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            float size = camera.orthographicSize;
            var position = camera.transform.position;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = name == "Scout" ? 3.15f : 1.65f;
                camera.transform.position = visual.transform.position + Vector3.up * .84f - camera.transform.forward * 8f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = timing ? "Temp/CharacterArt/DamageRefinementFrames" :
                    Path.GetFullPath("../ArtSource/Characters/Reviews/SurvivorDamage/Refined");
                Directory.CreateDirectory(folder);
                string file = phase == "DamageOnly" ? "Scout_Damage_Only_45.png" : name + "_Damage_" + phase + "_45.png";
                File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
            }
            finally
            {
                camera.orthographicSize = size;
                camera.transform.position = position;
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
