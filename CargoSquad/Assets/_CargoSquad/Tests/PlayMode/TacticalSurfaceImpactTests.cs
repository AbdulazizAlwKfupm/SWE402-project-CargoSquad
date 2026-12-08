#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CargoSquad.Combat;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class TacticalSurfaceImpactTests
    {
        const string Root = "Assets/_CargoSquad/";

        [UnityTest]
        public IEnumerator ReviewRifleHitsMetalAndConcrete()
        {
            var variants = new[] {
                "Scout/Scout_Recon_Review", "NavySoldier/NavySoldier_Review",
                "Heavy/HeavySoldier_Review", "Medic/FieldMedic_Review"
            };
            for (int i = 0; i < variants.Length; i++)
            {
                var path = Root + "Characters/Survivors/" + variants[i].Replace("/", "/Prefabs/") + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                var configured = prefab.GetComponent<TacticalSurfaceImpact>();
                Assert.IsNotNull(configured, path);
                using var fields = new SerializedObject(configured);
                Assert.AreEqual(i, fields.FindProperty("style").enumValueIndex, path);
                Assert.IsNotNull(fields.FindProperty("sparkMaterial").objectReferenceValue, path);
                Assert.IsNotNull(fields.FindProperty("dustMaterial").objectReferenceValue, path);
            }

            EditorSceneManager.LoadSceneInPlayMode(Root + "Scenes/Preview/Survivors/NavySoldier_Review.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
            var rifle = preview.GetComponent<NavySoldierReviewInput>();
            var impacts = preview.Scout.GetComponent<TacticalSurfaceImpact>();
            var muzzle = preview.Scout.MuzzlePoint;
            Vector3 origin = muzzle.position;
            Vector3 direction = Vector3.right;
            var trace = typeof(NavySoldierReviewInput).GetMethod("Trace", BindingFlags.Instance | BindingFlags.NonPublic);
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.transform.position = origin + direction * 2.5f;
            target.transform.localScale = new Vector3(.23f, 2f, 2f);
            var camera = preview.View;
            var oldPosition = camera.transform.position;
            var oldSize = camera.orthographicSize;
            var oldRotation = camera.transform.rotation;
            var oldTime = Time.timeScale;
            const string captureMarker = "Temp/CharacterArt/tactical-impact-record";
            bool record = File.Exists(captureMarker);
            bool concreteOnly = File.Exists("Temp/CharacterArt/tactical-concrete-record");
            var folder = Path.GetFullPath("../ArtSource/Characters/Reviews/TacticalImpacts");
            var materialRenderer = target.GetComponent<Renderer>();

            try
            {
                Time.timeScale = 0;
                foreach (bool metal in concreteOnly ? new[] { false } : new[] { true, false })
                {
                    var surfaceName = metal ? "Metal" : "Concrete";
                    target.name = surfaceName + " impact target";
                    string materialName = metal ? "Dark Galvanized Steel" : "Concrete Walls";
                    materialRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root +
                        $"Environment/IndustrialExpansion/Materials/{materialName}.mat");
                    Assert.IsNotNull(materialRenderer.sharedMaterial);
                    Physics.SyncTransforms();
                    Assert.IsTrue(Physics.Raycast(origin, direction, out var expected, 3f));
                    Assert.AreSame(target.GetComponent<BoxCollider>(), expected.collider);

                    var returned = (Vector3)trace.Invoke(rifle, new object[] { origin, direction, true });
                    Assert.That(Vector3.Distance(returned, expected.point), Is.LessThan(.001f));
                    var systemName = metal ? "Tactical impact sparks" : "Tactical impact dust";
                    var particles = impacts.transform.Find(systemName).GetComponent<ParticleSystem>();
                    var chips = impacts.transform.Find("Tactical impact chips").GetComponent<ParticleSystem>();
                    var sample = new ParticleSystem.Particle[16];
                    int count = particles.GetParticles(sample);
                    Assert.Greater(count, 0);
                    for (int i = 0; i < count; i++)
                    {
                        Assert.That(Vector3.Distance(sample[i].position, expected.point + expected.normal * .012f), Is.LessThan(.001f));
                        Assert.Greater(Vector3.Dot(sample[i].velocity, expected.normal), 0f);
                    }
                    Assert.Greater(chips.particleCount, 0);
                    if (record || concreteOnly)
                    {
                        Directory.CreateDirectory(folder);
                        camera.orthographicSize = 1.45f;
                        if (concreteOnly)
                        {
                            camera.transform.rotation = Quaternion.Euler(0, 33f, 0) * oldRotation;
                            camera.orthographicSize = .85f;
                        }
                        camera.transform.position = expected.point - direction * .15f - camera.transform.forward * 10f;
                        particles.Simulate(.065f, false, false, false);
                        chips.Simulate(.065f, false, false, false);
                        Capture(camera, Path.Combine(folder, concreteOnly
                            ? "TacticalImpact_Concrete_Refined.png" : $"TacticalImpact_{surfaceName}.png"));
                    }
                    particles.Clear(false);
                    chips.Clear(false);
                    Debug.Log($"{surfaceName}: {count} primary impact particles at {expected.point}, normal {expected.normal}.");
                }

                if (!concreteOnly)
                {
                    target.AddComponent<Health>();
                    trace.Invoke(rifle, new object[] { origin, direction, true });
                    Assert.AreEqual(0, impacts.transform.Find("Tactical impact dust").GetComponent<ParticleSystem>().particleCount,
                        "Damageable targets should keep their existing feedback.");
                }
            }
            finally
            {
                camera.orthographicSize = oldSize;
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                Time.timeScale = oldTime;
                Object.Destroy(target);
            }
        }

        static void Capture(Camera camera, string path)
        {
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
