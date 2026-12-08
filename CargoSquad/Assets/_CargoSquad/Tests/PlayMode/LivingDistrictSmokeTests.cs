#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Bunker;
using CargoSquad.Maps;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class LivingDistrictSmokeTests
    {
        [UnityTest]
        public IEnumerator SeededEffectsFollowDistrictAndHelicopter()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath,
                    "DistrictSmoke-" + Guid.NewGuid() + ".json");
                foreach (int seed in new[] { 101, 202 })
                {
                    DeploymentSeeds.ResetSession();
                    DeploymentSeeds.ReplayNextForDebug(seed);
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    yield return null;
                    var map = Object.FindFirstObjectByType<SeededMapGenerator>();
                    Assert.AreEqual(seed, map.Plan.Seed);
                    Assert.IsFalse(RenderSettings.fog);
                    var wash = map.ExtractionGroup.Find("Rotor downwash dust").GetComponent<ParticleSystem>();
                    var flecks = map.ExtractionGroup.Find("Rotor downwash flecks").GetComponent<ParticleSystem>();
                    Assert.AreEqual(0, wash.particleCount);
                    var selection = Object.FindFirstObjectByType<CharacterSelection>();
                    selection.StartSelectedCharacter();
                    yield return null;
                    var camera = Camera.main;
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.5f));
                    camera.GetComponent<TopDownCameraFollow>().enabled = false;
                    Frame(camera, wash.transform.position, 4.5f);
                    yield return WaitFor(() => wash.particleCount >= 5 && flecks.particleCount > 0, "active rotor dust and debris");
                    Assert.AreEqual(1, map.ExtractionGroup.GetComponentsInChildren<ParticleSystem>()
                        .Count(system => system.name == wash.name));
                    var samples = new ParticleSystem.Particle[28];
                    int count = wash.GetParticles(samples);
                    for (int i = 0; i < count; i++)
                    {
                        var point = samples[i].position;
                        Assert.That(point.y, Is.InRange(.04f, .65f));
                        Assert.Less(Vector3.ProjectOnPlane(point - wash.transform.position, Vector3.up).magnitude, 4f);
                    }
                    if (seed == 101)
                    {
                        Frame(camera, wash.transform.position + Vector3.up * 1.7f, 5.4f);
                        yield return new WaitForSeconds(.85f);
                        Capture(camera, "Downwash");
                    }
                    var soundscape = Object.FindFirstObjectByType<IndustrialSoundscape>();
                    soundscape.enabled = false;
                    yield return WaitFor(() => wash.particleCount == 0 && flecks.particleCount == 0, "rotor shutdown cleanup");
                    soundscape.enabled = true;

                    var modules = map.Bindings.ToDictionary(b => b.placementId, b => b.module);
                    var facility = modules["south-machinery"];
                    var district = facility.GetComponentsInChildren<ParticleSystem>();
                    Assert.AreEqual(1, district.Count(p => p.name == "Generator exhaust steam"));
                    Assert.AreEqual(1, district.Count(p => p.name == "Generator control sparks"));
                    Assert.AreEqual(1, district.Count(p => p.name == "Machinery dust"));
                    foreach (var key in new[] { "warehouse-01", "warehouse-02", "power-room", "south-machinery", "service-cable-spools" })
                    {
                        var module = modules[key];
                        var effects = module.GetComponentsInChildren<ParticleSystem>();
                        Assert.IsNotEmpty(effects, key);
                        foreach (var effect in effects)
                        {
                            Assert.Greater(effect.transform.position.y, .03f, effect.name);
                            Assert.IsFalse(Physics.CheckSphere(effect.transform.position, .04f, ~0, QueryTriggerInteraction.Ignore), effect.name);
                        }
                    }
                    Frame(camera, facility.transform.position, 4f);
                    var steam = district.Single(p => p.name == "Generator exhaust steam");
                    var sparks = district.Single(p => p.name == "Generator control sparks");
                    var dust = district.Single(p => p.name == "Machinery dust");
                    bool observedSteam = false, observedSparks = false, observedDust = false;
                    yield return WaitFor(() =>
                    {
                        observedSteam |= steam.particleCount > 0;
                        observedSparks |= sparks.particleCount > 0;
                        observedDust |= dust.particleCount > 0;
                        return observedSteam && observedSparks && observedDust;
                    }, "independent steam, sparks and dust bursts");
                    if (seed == 101)
                    {
                        yield return WaitFor(() => steam.particleCount > 0 && sparks.particleCount > 0, "steam and sparks capture");
                        yield return new WaitForSeconds(.07f);
                        Capture(camera, "Steam_And_Sparks");
                        yield return WaitFor(() => dust.particleCount > 0, "district dust capture");
                        Frame(camera, facility.transform.position + facility.transform.right * 1.1f, 5.4f);
                        yield return new WaitForSeconds(.18f);
                        Capture(camera, "District_Dust");
                    }
                    var atmosphere = Object.FindFirstObjectByType<IndustrialAtmosphereVfx>();
                    atmosphere.enabled = false;
                    Assert.IsTrue(district.All(p => p.particleCount == 0));
                    Debug.Log($"Seed {seed}: wash stayed above the helipad and cleared on shutdown. Seeded module emitters were clear of solid geometry and emitted on independent schedules.");
                }
            }
            finally
            {
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator WaitFor(Func<bool> condition, string label)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), label);
        }

        static void Frame(Camera camera, Vector3 focus, float size)
        {
            camera.transform.position = focus + Vector3.up * .55f - camera.transform.forward * 30f;
            camera.orthographicSize = size;
        }

        static void Capture(Camera camera, string name)
        {
            if (!File.Exists("Temp/CharacterArt/part8-record")) return;
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/PostProcessing/Reviews/LivingDistrict");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + "_Seed101.png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
#endif
