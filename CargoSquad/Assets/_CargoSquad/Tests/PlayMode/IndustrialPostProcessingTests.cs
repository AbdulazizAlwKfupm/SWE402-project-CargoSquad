#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class IndustrialPostProcessingTests
    {
        const int Width = 1920, Height = 1080;
        const string Root = "Assets/_CargoSquad/";

        [UnityTest]
        public IEnumerator Seed101CinematicWithoutFog()
        {
            DeploymentSeeds.ResetSession();
            DeploymentSeeds.ReplayNextForDebug(101);
            EditorSceneManager.LoadSceneInPlayMode(Root + "Scenes/Main/IndustrialExpansionLargePrototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var scene = SceneManager.GetActiveScene();
            var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
            Assert.AreEqual(101, generator.Plan.Seed);
            Assert.IsFalse(RenderSettings.fog);
            Assert.IsNull(Shader.Find("CargoSquad/Industrial/District Mist"));
            Assert.IsNull(GameObject.Find("Seeded District Mist"));
            var atmosphere = GameObject.Find("Industrial Atmosphere");
            var particles = atmosphere.GetComponentsInChildren<ParticleSystem>();
            CollectionAssert.AreEquivalent(new[] { "West Wall Service Pipe Steam", "Warehouse Interior Dust",
                "East Boundary Rubble Dust", "East Warehouse Electrical Cabinet Sparks" }, particles.Select(p => p.name));

            var selection = Object.FindFirstObjectByType<CharacterSelection>();
            selection.StartSelectedCharacter();
            var timeout = Time.realtimeSinceStartup + 5f;
            while ((particles[0].particleCount == 0 || particles[1].particleCount == 0 ||
                particles[2].particleCount == 0) && Time.realtimeSinceStartup < timeout)
                yield return null;
            foreach (var ambient in particles.Where(p => !p.name.EndsWith("Sparks")))
                Assert.Greater(ambient.particleCount, 0, ambient.name);

            var camera = Camera.main;
            Assert.IsTrue(camera.orthographic);
            Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45).Within(.5f));
            var cameraData = camera.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UniversalAdditionalCameraData");
            using var cameraSettings = new SerializedObject(cameraData);
            Assert.IsTrue(cameraSettings.FindProperty("m_RenderPostProcessing").boolValue);
            Assert.AreEqual(2, cameraSettings.FindProperty("m_Antialiasing").intValue);
            Assert.AreEqual(2, cameraSettings.FindProperty("m_AntialiasingQuality").intValue);
            Assert.AreEqual(-1, cameraSettings.FindProperty("m_RendererIndex").intValue);

            var volume = atmosphere.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "Volume");
            Assert.IsTrue(volume.isActiveAndEnabled);
            using var volumeSettings = new SerializedObject(volume);
            Assert.IsTrue(volumeSettings.FindProperty("m_IsGlobal").boolValue);
            Assert.AreNotEqual(0, cameraSettings.FindProperty("m_VolumeLayerMask").intValue & (1 << volume.gameObject.layer));
            var profile = (Object)volume.GetType().GetField("sharedProfile").GetValue(volume);
            Assert.AreEqual("CargoSquad_Cinematic_Industrial", profile.name);
            using var profileSettings = new SerializedObject(profile);
            var components = profileSettings.FindProperty("components");
            Assert.AreEqual(3, components.arraySize);
            var effects = Enumerable.Range(0, components.arraySize)
                .Select(i => components.GetArrayElementAtIndex(i).objectReferenceValue).ToDictionary(c => c.name);
            using var color = new SerializedObject(effects["ColorAdjustments"]);
            using var tone = new SerializedObject(effects["Tonemapping"]);
            using var bloom = new SerializedObject(effects["Bloom"]);
            foreach (var effect in new[] { color, tone, bloom })
                Assert.IsTrue(effect.FindProperty("active").boolValue);
            Assert.AreEqual(2, tone.FindProperty("mode.m_Value").intValue);
            Assert.That(color.FindProperty("postExposure.m_Value").floatValue, Is.EqualTo(.10f).Within(.001f));
            Assert.AreEqual(12f, color.FindProperty("contrast.m_Value").floatValue);
            Assert.AreEqual(-10f, color.FindProperty("saturation.m_Value").floatValue);
            Assert.That(bloom.FindProperty("intensity.m_Value").floatValue, Is.EqualTo(.60f).Within(.001f));
            Assert.AreEqual(1f, bloom.FindProperty("threshold.m_Value").floatValue);
            Assert.That(bloom.FindProperty("scatter.m_Value").floatValue, Is.EqualTo(.70f).Within(.001f));
            using var pipeline = new SerializedObject(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline);
            Assert.AreEqual(1f, pipeline.FindProperty("m_RenderScale").floatValue);
            int rendererIndex = pipeline.FindProperty("m_DefaultRendererIndex").intValue;
            var rendererAsset = pipeline.FindProperty("m_RendererDataList").GetArrayElementAtIndex(rendererIndex).objectReferenceValue;
            using var renderer = new SerializedObject(rendererAsset);
            var features = renderer.FindProperty("m_RendererFeatures");
            var ssao = Enumerable.Range(0, features.arraySize)
                .Select(i => features.GetArrayElementAtIndex(i).objectReferenceValue)
                .Single(f => f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion");
            using var ao = new SerializedObject(ssao);
            Assert.IsTrue(ao.FindProperty("m_Active").boolValue);

            var broken = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                .SelectMany(r => r.sharedMaterials).Where(m => m && (!m.shader || m.shader.name == "Hidden/InternalErrorShader"));
            Assert.IsEmpty(broken.Select(m => m.name).Distinct().ToArray());
            var warning = camera.GetComponent<LowHealthFeedback>();
            Assert.IsTrue(warning.isActiveAndEnabled);
            Assert.Less(warning.Intensity, .01f);

            if (File.Exists("Temp/CharacterArt/industrial-no-fog-record"))
            {
                var evidence = Path.GetFullPath("../ArtSource/PostProcessing/Reviews");
                Directory.CreateDirectory(evidence);
                camera.GetComponent<TopDownCameraFollow>().enabled = false;
                camera.transform.position = generator.Plan.CargoPosition + Vector3.back * 3f -
                    camera.transform.forward * 31f;
                var target = new RenderTexture(Width, Height, 24);
                var previousTarget = camera.targetTexture;
                try
                {
                    camera.targetTexture = target;
                    Capture(camera, target, Path.Combine(evidence, "Industrial_No_Fog_Seed101.png"));
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    Object.Destroy(target);
                }
            }

            using var warningSettings = new SerializedObject(warning);
            var survivor = (Health)warningSettings.FindProperty("survivor").objectReferenceValue;
            survivor.ApplyDamage(survivor.Maximum * .6f);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.Greater(warning.Intensity, .8f);
            survivor.Restore(survivor.Maximum);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.Less(warning.Intensity, .2f);
        }

        [UnityTest]
        public IEnumerator FixedSeedCinematicAndHealthFeedback()
        {
            DeploymentSeeds.ResetSession();
            DeploymentSeeds.ReplayNextForDebug(101);
            EditorSceneManager.LoadSceneInPlayMode(Root + "Scenes/Main/IndustrialExpansionLargePrototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
            Assert.AreEqual(101, generator.Plan.Seed);
            var selection = Object.FindFirstObjectByType<CharacterSelection>();
            selection.StartSelectedCharacter();
            yield return null;
            yield return null;

            var camera = Camera.main;
            var warning = camera.GetComponent<LowHealthFeedback>();
            using var healthSettings = new SerializedObject(warning);
            var health = (Health)healthSettings.FindProperty("survivor").objectReferenceValue;
            Assert.IsTrue(camera.orthographic);
            Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45).Within(.5f));
            var cameraData = camera.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UniversalAdditionalCameraData");
            var post = cameraData.GetType().GetProperty("renderPostProcessing");
            Assert.IsTrue((bool)post.GetValue(cameraData));
            using var cameraSettings = new SerializedObject(cameraData);
            Assert.AreEqual(2, cameraSettings.FindProperty("m_Antialiasing").intValue);
            Assert.AreEqual(2, cameraSettings.FindProperty("m_AntialiasingQuality").intValue);
            var atmosphere = GameObject.Find("Industrial Atmosphere").GetComponents<MonoBehaviour>()
                .Single(c => c.GetType().Name == "Volume");
            var profile = atmosphere.GetType().GetField("sharedProfile");
            var cinematic = (Object)profile.GetValue(atmosphere);
            Assert.AreEqual("CargoSquad_Cinematic_Industrial", cinematic.name);
            var original = AssetDatabase.LoadMainAssetAtPath(Root + "Environment/IndustrialExpansion/Industrial Atmosphere.asset");
            Assert.IsNotNull(original);

            // Freeze one real deployment and render the same gameplay camera into a 1080p target.
            var evidence = Path.GetFullPath("../ArtSource/PostProcessing/Reviews");
            bool record = File.Exists("Temp/CharacterArt/industrial-post-record");
            if (record)
            {
                // Frame the seed's cargo warehouse using the authored 45-degree gameplay camera.
                var cargo = generator.Plan.CargoPosition;
                var player = cargo + new Vector3(-1.6f, 0, -4.8f);
                player.y = health.transform.position.y;
                var body = health.GetComponent<Rigidbody>();
                body.position = player;
                body.transform.position = player;
                camera.GetComponent<TopDownCameraFollow>().enabled = false;
                camera.transform.position = cargo + Vector3.back * 3f - camera.transform.forward * 24f;
                Physics.SyncTransforms();
                yield return null;
            }
            var target = new RenderTexture(Width, Height, 24);
            var oldTarget = camera.targetTexture;
            var oldTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                camera.targetTexture = target;
                if (record)
                {
                    Directory.CreateDirectory(evidence);
                    profile.SetValue(atmosphere, original);
                    Capture(camera, target, Path.Combine(evidence, "Industrial_Before.png"));
                    post.SetValue(cameraData, false);
                    Capture(camera, target, Path.Combine(evidence, "Industrial_Unprocessed.png"));
                    post.SetValue(cameraData, true);
                    profile.SetValue(atmosphere, cinematic);
                    Capture(camera, target, Path.Combine(evidence, "Industrial_After.png"));
                }
                var timings = new float[4];
                for (int pass = 0; pass < timings.Length; pass++)
                {
                    post.SetValue(cameraData, pass == 1 || pass == 2);
                    for (int warm = 0; warm < 8; warm++) yield return null;
                    float elapsed = 0;
                    for (int frame = 0; frame < 24; frame++)
                    {
                        yield return null;
                        elapsed += Time.unscaledDeltaTime;
                    }
                    timings[pass] = elapsed * 1000 / 24;
                }
                float off = (timings[0] + timings[3]) * .5f;
                float on = (timings[1] + timings[2]) * .5f;
                Debug.Log($"Industrial 1080p Editor frame time off [{timings[0]:F2}, {timings[3]:F2}] ms, on [{timings[1]:F2}, {timings[2]:F2}] ms. Mean {off:F2} vs {on:F2} ms, delta {on-off:F2} ms.");
            }
            finally
            {
                post.SetValue(cameraData, true);
                profile.SetValue(atmosphere, cinematic);
                camera.targetTexture = oldTarget;
                Time.timeScale = oldTimeScale;
                Object.Destroy(target);
            }

            Assert.Less(warning.Intensity, .01f);
            health.ApplyDamage(health.Maximum * .6f);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.Greater(warning.Intensity, .8f);
            health.Restore(health.Maximum);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.Less(warning.Intensity, .2f);
        }

        static void Capture(Camera camera, RenderTexture target, string path)
        {
            var previous = RenderTexture.active;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            try
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }
    }
}
#endif
