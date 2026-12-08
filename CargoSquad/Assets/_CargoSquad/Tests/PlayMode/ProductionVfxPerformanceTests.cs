#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class ProductionVfxPerformanceTests
    {
        const int SampleCount = 60;
        const string ScenePath = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";

        [UnityTest]
        public IEnumerator MatchedCombatRenderFrames()
        {
            string oldSave = BunkerRepository.FilePathOverride;
            float oldScale = Time.timeScale;
            var rows = new System.Collections.Generic.List<string>
            {
                "seed,pass,condition,frames,mean_ms,p95_ms,fps_equivalent,main_thread_ms,render_thread_ms,gpu_ms,gc_bytes_per_frame,gc_peak_bytes,scene_particle_systems,active_particle_systems,live_particles,visible_particle_systems,test_hidden_renderers"
            };
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "VfxPerf-" + Guid.NewGuid() + ".json");
                foreach (int seed in new[] { 101, 202 })
                {
                    DeploymentSeeds.ResetSession();
                    DeploymentSeeds.ReplayNextForDebug(seed);
                    EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    yield return null;
                    Assert.AreEqual(seed, Object.FindFirstObjectByType<SeededMapGenerator>().Plan.Seed);
                    Assert.IsFalse(RenderSettings.fog);
                    var selection = Object.FindFirstObjectByType<CharacterSelection>();
                    selection.StartSelectedCharacter();
                    yield return null;
                    Assert.IsTrue(selection.HasStarted);
                    var player = Object.FindFirstObjectByType<PlayerController>();
                    var body = player.GetComponent<Rigidbody>();
                    var camera = Camera.main;
                    Assert.IsTrue(camera && camera.orthographic);
                    Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45f).Within(.5f));
                    var follow = camera.GetComponent<TopDownCameraFollow>();
                    follow.enabled = false;
                    var soundscape = Object.FindFirstObjectByType<IndustrialSoundscape>();
                    var focus = soundscape.Helicopter.transform.position;
                    focus.y = 1f;
                    var staging = focus + Vector3.right * 3f;
                    body.position = staging;
                    body.transform.position = staging;
                    body.linearVelocity = Vector3.zero;
                    camera.transform.position = focus - camera.transform.forward * 30f;
                    Physics.SyncTransforms();
                    var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                    var entries = director.Entries.ToArray();
                    foreach (var entry in entries) { entry.weight = 0; entry.unlockAfterSeconds = 0; }
                    int index = 0;
                    foreach (var entry in entries)
                    {
                        entry.weight = 1;
                        bool spawned = false;
                        for (int attempt = 0; attempt < 30 && !spawned; attempt++)
                        {
                            spawned = director.TrySpawnOne();
                            if (!spawned) yield return null;
                        }
                        entry.weight = 0;
                        Assert.IsTrue(spawned, entry.name);
                        var enemy = director.ActiveEnemies.Last();
                        if (enemy.TryGetComponent<MutatedWolfAI>(out var wolf)) wolf.enabled = false;
                        if (enemy.TryGetComponent<ArmoredCreatureAI>(out var armored)) armored.enabled = false;
                        if (enemy.TryGetComponent<AcidSpitterAI>(out var spitter)) spitter.enabled = false;
                        if (NavMesh.SamplePosition(staging + new Vector3(1.4f + 1.3f * index, 0f, 1.7f), out var hit, 3f, NavMesh.AllAreas))
                            enemy.GetComponent<NavMeshAgent>().Warp(hit.position);
                        index++;
                    }
                    yield return new WaitForSeconds(1f);
                    var weapon = player.GetComponent<PlayerWeapon>();
                    weapon.AimAtScreen(camera.WorldToScreenPoint(staging + Vector3.right * 6f));
                    if (!weapon.TryFire())
                        selection.ActiveVisual.GetComponent<ReviewMuzzleFlash>().Fire();
                    var selectedEnemy = director.ActiveEnemies.First();
                    selectedEnemy.GetComponent<Health>().ApplyDamage(4f, selectedEnemy.transform.position + Vector3.up, Vector3.up);
                    player.GetComponent<Health>().ApplyDamageFrom(12f, Vector3.right, true);
                    Time.timeScale = 0f;
                    var particles = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
                    foreach (var particle in particles) if (particle.isPlaying) particle.Pause(false);
                    int liveSystems = particles.Count(p => p.particleCount > 0);
                    int liveCount = particles.Sum(p => p.particleCount);
                    Assert.Greater(liveSystems, 0);
                    var particleRenderers = particles.Select(p => p.GetComponent<ParticleSystemRenderer>()).Where(r => r).ToArray();
                    var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                    int visibleSystems = particles.Count(p => p.particleCount > 0 &&
                        GeometryUtility.TestPlanesAABB(planes, p.GetComponent<ParticleSystemRenderer>().bounds));
                    var effects = particleRenderers.Cast<Renderer>().Concat(
                        Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                            .Where(line => line.GetComponentInParent<WeaponFeedback>() ||
                                line.GetComponentInParent<ReviewAbilityEffects>() ||
                                line.GetComponentInParent<MonsterAttackEffects>())).Distinct().ToArray();
                    var hidden = effects.Select(r => r.forceRenderingOff).ToArray();
                    var data = camera.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UniversalAdditionalCameraData");
                    var post = data.GetType().GetProperty("renderPostProcessing");
                    Assert.IsTrue((bool)post.GetValue(data));
                    var target = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.DefaultHDR);
                    var oldTarget = camera.targetTexture;

                    using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
                    using var render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread");
                    using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time");
                    using var allocation = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                    var clock = Stopwatch.StartNew();
                    var times = new double[SampleCount];
                    try
                    {
                        camera.targetTexture = target;
                        // A/B/B/A order balances warmup and background load. Both arms
                        // retain the same scene objects and frozen gameplay/particle state.
                        for (int pass = 0; pass < 4; pass++)
                        {
                            bool enabledEffects = pass == 0 || pass == 3;
                            post.SetValue(data, enabledEffects);
                            for (int i = 0; i < effects.Length; i++)
                                if (effects[i]) effects[i].forceRenderingOff = !enabledEffects || hidden[i];
                            for (int warm = 0; warm < 20; warm++) yield return null;
                            double total = 0;
                            long mainTotal = 0, renderTotal = 0, gpuTotal = 0, gcTotal = 0, gcPeak = 0;
                            for (int frame = 0; frame < SampleCount; frame++)
                            {
                                double start = clock.Elapsed.TotalMilliseconds;
                                yield return null;
                                times[frame] = clock.Elapsed.TotalMilliseconds - start;
                                total += times[frame];
                                if (main.Valid) mainTotal += main.LastValue;
                                if (render.Valid) renderTotal += render.LastValue;
                                if (gpu.Valid) gpuTotal += gpu.LastValue;
                                if (allocation.Valid)
                                {
                                    long bytes = allocation.LastValue;
                                    gcTotal += bytes;
                                    gcPeak = Math.Max(gcPeak, bytes);
                                }
                            }
                            Array.Sort(times);
                            double ms = total / SampleCount;
                            string condition = enabledEffects ? "approved_on" : "post_and_effect_draws_off";
                            string row = FormattableString.Invariant($"{seed},{pass + 1},{condition},{SampleCount},{ms:F3},{times[56]:F3},{1000 / ms:F2},{Timing(mainTotal)},{Timing(renderTotal)},{Timing(gpuTotal)},{(allocation.Valid ? (gcTotal / SampleCount).ToString(CultureInfo.InvariantCulture) : "n/a")},{(allocation.Valid ? gcPeak.ToString(CultureInfo.InvariantCulture) : "n/a")},{particles.Length},{liveSystems},{liveCount},{(enabledEffects ? visibleSystems : 0)},{(enabledEffects ? 0 : effects.Length)}");
                            rows.Add(row);
                            UnityEngine.Debug.Log(row);
                        }
                    }
                    finally
                    {
                        post.SetValue(data, true);
                        for (int i = 0; i < effects.Length; i++)
                            if (effects[i]) effects[i].forceRenderingOff = hidden[i];
                        foreach (var particle in particles) if (particle && particle.isPaused) particle.Play(false);
                        camera.targetTexture = oldTarget;
                        RenderTexture.ReleaseTemporary(target);
                        follow.enabled = true;
                        Time.timeScale = 1f;
                    }
                }
                string folder = Path.GetFullPath("../ArtSource/PostProcessing/Reviews/VfxPerformance");
                Directory.CreateDirectory(folder);
                File.WriteAllLines(Path.Combine(folder, "Production_1080p_Editor.csv"), rows);
            }
            finally
            {
                BunkerRepository.FilePathOverride = oldSave;
                Time.timeScale = oldScale;
            }
        }

        static string Timing(long total) => total > 0
            ? (total / (SampleCount * 1e6)).ToString("F3", CultureInfo.InvariantCulture)
            : "n/a";
    }
}
#endif
