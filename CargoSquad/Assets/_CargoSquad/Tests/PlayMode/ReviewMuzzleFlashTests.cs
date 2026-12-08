#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Combat;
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
    public sealed class ReviewMuzzleFlashTests
    {
        [UnityTest]
        public IEnumerator FourWeaponsFlashOnceAtAnimatedMuzzles()
        {
            var settings = InputSystem.settings;
            var oldBackground = settings.backgroundBehavior;
            var oldInputBehavior = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldFrameRate = Time.captureFramerate;
            Keyboard keyboard = null;
            Mouse mouse = null;
            Action input = null;
            NavyReviewFrameObserver observer = null;
            var folder = Path.GetFullPath("../ArtSource/Characters/Reviews/TacticalMuzzles");
            bool record = File.Exists("Temp/CharacterArt/tactical-muzzles-record");
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                foreach (var item in new[] {
                    (scene: "HeavySoldier_Review", style: "Heavy", count: new[] { 2, 5, 1 }),
                    (scene: "Scout_Recon_Review", style: "Scout", count: new[] { 1, 0, 1 }),
                    (scene: "NavySoldier_Review", style: "Navy", count: new[] { 1, 2, 0 }),
                    (scene: "FieldMedic_Review", style: "Medic", count: new[] { 0, 3, 0 })
                })
                {
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/" + item.scene + ".unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                    var visual = preview.Scout;
                    var camera = preview.View;
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.1f));
                    Assert.IsNotNull(visual.GetComponent<ReviewMuzzleFlash>());
                    var heavy = Object.FindFirstObjectByType<HeavySoldierReview>() ? visual.GetComponentInParent<PlayerWeapon>() : null;
                    var scout = preview.GetComponent<ScoutReviewBurstWeapon>();
                    var rifle = preview.GetComponent<NavySoldierReviewInput>();
                    int initialAmmo = heavy ? heavy.Magazine : 0;
                    int frame = 0, seen = 0, captureFrame = -1;
                    var aimDirections = new System.Collections.Generic.List<Vector3>();
                    TacticalShotgunFlash emitter = null;
                    input = () =>
                    {
                        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                        keyboard.MakeCurrent();
                        mouse.MakeCurrent();
                        InputState.Change(keyboard, default(KeyboardState));
                        bool left = item.style == "Heavy" ? frame >= 12 && frame < 26 :
                            item.style == "Navy" ? frame >= 12 && frame < 45 : frame == 16;
                        Vector3 direction = item.style == "Navy" && frame >= 26 ? Vector3.back : Vector3.right;
                        var point = camera.WorldToScreenPoint(visual.transform.position + Vector3.up * 1.15f + direction * 3.2f);
                        InputState.Change(mouse, new MouseState { position = point, buttons = (ushort)(left ? 3 : frame >= 8 ? 2 : 0) });
                    };
                    InputSystem.onAfterUpdate += input;
                    observer = visual.gameObject.AddComponent<NavyReviewFrameObserver>();
                    observer.Sample = () =>
                    {
                        int shots = heavy ? initialAmmo - heavy.Magazine : scout ? scout.Shots : rifle.Shots;
                        var muzzle = visual.MuzzlePoint;
                        var instances = muzzle.GetComponentsInChildren<TacticalShotgunFlash>();
                        Assert.LessOrEqual(instances.Length, shots == 0 ? 0 : 1, item.style + " emitter count");
                        if (shots > seen)
                        {
                            Assert.AreEqual(seen + 1, shots, item.style);
                            var active = instances.Single();
                            if (emitter) Assert.AreSame(emitter, active, item.style + " pool reuse");
                            emitter = active;
                            Assert.AreEqual(item.style + " Review Muzzle", emitter.name);
                            Assert.AreSame(muzzle, emitter.transform.parent);
                            Assert.That(Vector3.Distance(muzzle.position, emitter.transform.position), Is.LessThan(.001f));
                            aimDirections.Add(muzzle.forward);
                            int effectIndex = 0;
                            foreach (string effect in new[] { "Flash", "Sparks", "Smoke" })
                            {
                                var system = emitter.transform.Find(effect).GetComponent<ParticleSystem>();
                                var particles = new ParticleSystem.Particle[24];
                                int count = system.GetParticles(particles);
                                var newborn = particles.Take(count).Where(p => p.startLifetime - p.remainingLifetime < .001f).ToArray();
                                Assert.AreEqual(item.count[effectIndex++], newborn.Length, item.style + " " + effect);
                                foreach (var particle in newborn)
                                {
                                    Vector3 offset = particle.position - muzzle.position;
                                    if (item.style == "Heavy" && effect != "Sparks")
                                    {
                                        float forward = Vector3.Dot(offset, muzzle.forward);
                                        Assert.That(forward, Is.InRange(.085f, .15f));
                                        Assert.That((offset - muzzle.forward * forward).magnitude, Is.LessThan(.001f));
                                    }
                                    else Assert.That(offset.magnitude, Is.LessThan(.001f));
                                    Assert.Greater(Vector3.Dot(particle.velocity, muzzle.forward), 0f);
                                }
                            }
                            if (record && seen == 0 && (item.style == "Heavy" || item.style == "Medic"))
                                captureFrame = frame + 2;
                            seen = shots;
                        }
                        if (frame == captureFrame)
                        {
                            Directory.CreateDirectory(folder);
                            Capture(camera, visual, Path.Combine(folder, item.style + "_Muzzle_45.png"));
                        }
                        frame++;
                    };
                    for (int tick = 0; tick < 78; tick++) yield return null;
                    if (item.style == "Navy")
                    {
                        Assert.GreaterOrEqual(seen, 4, "Navy automatic fire");
                        Assert.Greater(Vector3.Angle(aimDirections.First(), aimDirections.Last()), 20f);
                    }
                    else Assert.AreEqual(item.style == "Scout" ? 3 : 1, seen, item.style);
                    Assert.IsTrue(emitter, item.style);
                    Assert.IsTrue(emitter.GetComponentsInChildren<ParticleSystem>().All(p => p.particleCount == 0),
                        item.style + " muzzle particles should expire after firing");
                    Debug.Log($"{item.style}: {seen} fired rounds matched {seen} muzzle bursts on one pooled emitter.");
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
                Time.captureFramerate = oldFrameRate;
                settings.backgroundBehavior = oldBackground;
                settings.editorInputBehaviorInPlayMode = oldInputBehavior;
            }
        }

        static void Capture(Camera camera, ScoutReconVisual visual, string path)
        {
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var position = camera.transform.position;
            float size = camera.orthographicSize;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            // Isolate the muzzle in these captures so the long review tracers do not dominate the frame.
            var tracers = Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .Where(line => !line.forceRenderingOff).ToArray();
            try
            {
                camera.orthographicSize = 1.12f;
                camera.transform.position = Vector3.Lerp(visual.transform.position + Vector3.up * .8f,
                    visual.MuzzlePoint.position, .36f) - camera.transform.forward * 8f;
                camera.targetTexture = target;
                foreach (var line in tracers) line.forceRenderingOff = true;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                foreach (var line in tracers) line.forceRenderingOff = false;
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
