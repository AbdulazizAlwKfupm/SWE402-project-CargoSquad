#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// <summary>Final presentation audio on the seeded mission and the Scout/Navy reviews. Run with audio enabled.</summary>
    public sealed class FinalAudioIntegrationTests
    {
        const string SeededScene = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        readonly List<InputDevice> devices = new List<InputDevice>();

        static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

        string previousSave;
        [SetUp] public void ResetSeeds()
        {
            previousSave = BunkerRepository.FilePathOverride;
            BunkerRepository.FilePathOverride = System.IO.Path.Combine(Application.temporaryCachePath, "Audio-validation-" + System.Guid.NewGuid() + ".json");
            DeploymentSeeds.ResetSession();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            BunkerRepository.FilePathOverride = previousSave;
            foreach (var device in devices) if (device.added) InputSystem.RemoveDevice(device);
            devices.Clear();
            Time.timeScale = 1;
            yield return null;
        }

        T Add<T>() where T : InputDevice { var d = InputSystem.AddDevice<T>(); devices.Add(d); return d; }

        static IEnumerator LoadSeeded(int? replay)
        {
            if (replay.HasValue) DeploymentSeeds.ReplayNextForDebug(replay.Value);
            EditorSceneManager.LoadSceneInPlayMode(SeededScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
            Assert.That(generator && generator.Generated && generator.NavigationReady, Is.True);
        }

        static IEnumerator Until(System.Func<bool> condition, float seconds, string label)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), label);
                yield return null;
            }
        }

        static IEnumerator AssertOutput(AudioSource source, string label)
        {
            var samples = new float[256];
            for (int i = 0; i < 30; i++)
            {
                source.GetOutputData(samples, 0);
                if (samples.Any(v => Mathf.Abs(v) > .00001f)) yield break;
                yield return new WaitForSecondsRealtime(.01f);
            }
            Assert.Fail(label + ": Unity DSP produced no source output (run audio tests without -nographics muting).");
        }

        static IEnumerator Hold(Keyboard keyboard, Key key, float seconds)
        {
            // Time-based: batch-mode frames can be ~1 ms, so a frame count would barely move the survivor.
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(key)); yield return null; }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
        }

        static int MachineryModules(IndustrialSoundscapeSettings settings, Scene scene) =>
            Object.FindObjectsByType<EnvironmentModule>(FindObjectsSortMode.None)
                .Count(m => m.gameObject.scene == scene && settings.machinery.Any(e => e.moduleId == m.ModuleId));

        [UnityTest]
        public IEnumerator SoundscapeFollowsMissionPhasesAndRebuildsOnceOnRetry()
        {
            yield return LoadSeeded(null);
            var scene = SceneManager.GetActiveScene();
            var soundscape = Object.FindObjectsByType<IndustrialSoundscape>(FindObjectsSortMode.None).Single();
            var settings = soundscape.Settings;
            Assert.That(soundscape.Phase, Is.EqualTo(SoundscapePhase.Selection));
            Assert.That(Time.timeScale, Is.Zero, "Character selection pause");

            // One bed, one helicopter on the helicopter module, one machinery voice per matching module.
            var emitters = Object.FindObjectsByType<IndustrialLoopEmitter>(FindObjectsSortMode.None);
            Assert.That(emitters.Count(e => e.Kind == IndustrialLoopEmitter.Role.Bed), Is.Zero);
            Assert.That(emitters.Count(e => e.Kind == IndustrialLoopEmitter.Role.Helicopter), Is.EqualTo(1));
            int machinery = MachineryModules(settings, scene);
            Assert.That(machinery, Is.GreaterThanOrEqualTo(2));
            Assert.That(emitters.Count(e => e.Kind == IndustrialLoopEmitter.Role.Machinery), Is.EqualTo(machinery));
            var heli = soundscape.Helicopter;
            var heliModule = heli.transform.parent.GetComponent<EnvironmentModule>();
            Assert.That(heliModule.ModuleId, Is.EqualTo(settings.helicopterModuleId));
            Assert.That(Vector3.Distance(heli.transform.position, heliModule.transform.TransformPoint(settings.helicopterLocalOffset)), Is.LessThan(.001f));
            Assert.That(heli.Source.spatialBlend, Is.EqualTo(1f));
            Assert.That(heli.Source.minDistance, Is.EqualTo(settings.helicopterMinDistance));
            Assert.That(heli.Source.maxDistance, Is.EqualTo(settings.helicopterMaxDistance));
            Assert.That(soundscape.Bed, Is.Null);
            foreach (var e in emitters)
            {
                Assert.That(e.Source.loop && !e.Source.isPlaying, Is.True, e.name + ": silent during selection");
                Assert.That(e.Source.dopplerLevel, Is.Zero, e.name);
                if (e.Kind != IndustrialLoopEmitter.Role.Machinery) continue;
                var module = e.transform.parent.GetComponent<EnvironmentModule>();
                var entry = settings.machinery.First(m => m.moduleId == module.ModuleId);
                Assert.That(Vector3.Distance(e.transform.position, module.transform.TransformPoint(entry.localOffset)), Is.LessThan(.001f),
                    "Emitter follows its seeded module instance");
            }

            // Selection: helicopter silent, yard bed faintly present; fades run on unscaled time.
            yield return new WaitForSecondsRealtime(1.8f);
            Assert.That(heli.Level, Is.Zero);
            Assert.That(emitters.All(e => !e.Source.isPlaying && e.Source.volume == 0), Is.True);
            int sourcesAtSelection = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length;

            // Mission active: helicopter fades in smoothly, never instantly, and nothing emits gameplay noise.
            var carrier = Object.FindFirstObjectByType<CargoInteractor>();
            int noises = 0; carrier.NoiseEmitted += _ => noises++;
            foreach (var wolf in Object.FindObjectsByType<MutatedWolfAI>(FindObjectsSortMode.None)) wolf.enabled = false;
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            carrier.GetComponent<Health>().ResetMaximum(100000f); // after Start, which applies the survivor maximum
            var nearHelipad = Object.FindFirstObjectByType<SeededMapGenerator>().ExtractionGroup.position + new Vector3(-3, 1, 1);
            var survivor = carrier.GetComponent<Rigidbody>(); survivor.position = nearHelipad; survivor.transform.position = nearHelipad; survivor.linearVelocity = Vector3.zero;
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(soundscape.Phase, Is.EqualTo(SoundscapePhase.Active));
            Assert.That(heli.Level, Is.InRange(.05f, .5f), "Helicopter fade-in is gradual");
            yield return Until(() => heli.Level >= 1f, settings.helicopterFadeInSeconds + 1f, "helicopter reaches full level");
            Assert.That(heli.Source.volume, Is.EqualTo(settings.helicopterVolume).Within(.001f));
            // The helicopter is spatial (audible near the helipad only), so listen from beside it, clear of the extraction trigger.

            yield return new WaitForSecondsRealtime(.3f);
            yield return AssertOutput(heli.Source, "helicopter loop");
            Assert.That(noises, Is.Zero, "Environment audio never emits GameplayNoise");

            // Mission result pause: helicopter fades out, bed/machinery duck but keep playing for the report.
            var mission = Object.FindFirstObjectByType<CargoExtraction>();
            var health = carrier.GetComponent<Health>(); health.ApplyDamage(health.Maximum);
            yield return Until(() => mission.Result.Outcome == MissionOutcome.SurvivorKilled, 3f, "result finalized");
            yield return null;
            Assert.That(Time.timeScale, Is.Zero, "Result pause");
            Assert.That(soundscape.Phase, Is.EqualTo(SoundscapePhase.Result));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(heli.Level, Is.InRange(.05f, .95f), "Helicopter fade-down is gradual");
            yield return Until(() => heli.Level <= 0f, settings.helicopterFadeOutSeconds + 1f, "helicopter fades out");
            Assert.That(emitters.Where(e => e).All(e => !e.Source.isPlaying), Is.True, "Environment stops during the report");

            // Retry: one new seed and exactly one fresh soundscape with the same voice count.
            int seed = Object.FindFirstObjectByType<SeededMapGenerator>().Plan.Seed;
            int count = DeploymentSeeds.Session.DeploymentCount;
            var oldScape = soundscape;
            Object.FindFirstObjectByType<MissionResultPanel>().RestartButton.onClick.Invoke();
            yield return Until(() => { var s = Object.FindFirstObjectByType<IndustrialSoundscape>(); return s && s != oldScape && s.Helicopter; },
                15f, "redeployed scene with soundscape");
            yield return null;
            var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
            Assert.That(generator.Plan.Seed, Is.Not.EqualTo(seed));
            Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(count + 1), "Exactly one new seed");
            Assert.That(Object.FindObjectsByType<IndustrialSoundscape>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            var fresh = Object.FindObjectsByType<IndustrialLoopEmitter>(FindObjectsSortMode.None);
            Assert.That(fresh.Length, Is.EqualTo(emitters.Length), "No duplicate loops after redeployment");
            Assert.That(fresh.Count(e => e.Kind == IndustrialLoopEmitter.Role.Helicopter), Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length, Is.EqualTo(sourcesAtSelection),
                "Same AudioSource count at the same phase of a fresh deployment");
            var newScape = Object.FindFirstObjectByType<IndustrialSoundscape>();
            newScape.Build();
            Assert.That(Object.FindObjectsByType<IndustrialLoopEmitter>(FindObjectsSortMode.None).Length, Is.EqualTo(fresh.Length),
                "Repeated build never duplicates emitters");
        }

        [UnityTest]
        public IEnumerator AllLoopsAreIdentifiedSpatialAndSilentAwayAcrossThreeSeeds()
        {
            foreach (int seed in new[] {101,202,303})
            {
                yield return LoadSeeded(seed);
                var scape = Object.FindFirstObjectByType<IndustrialSoundscape>();
                Camera.main.GetComponent<TopDownCameraFollow>().enabled = false; // Fixed listener for exact acoustic-distance assertions.
                var loops = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Where(s => s.loop).ToArray();
                Assert.That(loops.Length, Is.EqualTo(3));
                Assert.That(loops.All(s => s.spatialBlend == 1 && s.GetComponentInParent<IndustrialLoopEmitter>()), Is.True);
                Assert.That(loops.Any(s => s.clip.name == "IndustrialAmbienceLoop"), Is.False);
                Assert.That(loops.All(s => !s.isPlaying && s.volume == 0), Is.True, "Selection is silent");
                foreach (var enemy in Object.FindObjectsByType<EnemyAudio>(FindObjectsSortMode.None)) enemy.gameObject.SetActive(false);
                Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
                var body = Object.FindFirstObjectByType<CargoInteractor>().GetComponent<Rigidbody>(); body.GetComponent<PlayerController>().enabled = false; body.isKinematic = true;
                var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
                foreach (var emitter in scape.Emitters)
                {
                    var module = emitter.transform.parent.GetComponent<EnvironmentModule>();
                    var near = emitter.Kind == IndustrialLoopEmitter.Role.Helicopter ? generator.ExtractionGroup.position + new Vector3(-3,1,1) :
                        module.transform.TransformPoint(new Vector3(module.Footprint.extents.x + .55f,1,0));
                    body.position = near; body.transform.position = near; yield return new WaitForSecondsRealtime(.1f);
                    yield return Until(() => emitter.Source.isPlaying, 1f, emitter.ModuleId + " local playback at distance " + emitter.SurvivorDistance);
                    Assert.That(Vector3.Distance(emitter.Source.transform.position, scape.ListenerTransform.position),
                        Is.EqualTo(Vector3.Distance(emitter.transform.position, body.position)).Within(.01f), "Survivor-relative 3D attenuation");
                }
                var points = new[] {new Vector3(-24,1,-17),new Vector3(0,1,0)}.Concat(generator.Catalog.CargoHosts.Select(i => {
                    var b = generator.Bindings.Single(m => m.placementId == generator.Catalog.Modules[i].PlacementId).module;
                    var point = b.transform.TransformPoint(b.Sockets.Single(socket => socket.id == "cargo").position);point.y=1;return point;}));
                foreach (var point in points)
                {
                    body.position = point; body.transform.position = point;
                    yield return Until(() => loops.All(source => source.volume == 0 && !source.isPlaying), 1f, "No distant loops at " + point + " seed " + seed);
                }
            }
        }

        [UnityTest]
        public IEnumerator SameDebugSeedPlacesEmittersIdentically()
        {
            Vector3[] Snapshot() => Object.FindObjectsByType<IndustrialLoopEmitter>(FindObjectsSortMode.None)
                .Where(e => e.Kind != IndustrialLoopEmitter.Role.Bed).OrderBy(e => e.ModuleId).ThenBy(e => e.transform.position.x)
                .Select(e => e.transform.position).ToArray();
            yield return LoadSeeded(101);
            var first = Snapshot();
            yield return LoadSeeded(101);
            var again = Snapshot();
            Assert.That(again.Length, Is.EqualTo(first.Length));
            for (int i = 0; i < first.Length; i++) Assert.That(Vector3.Distance(first[i], again[i]), Is.LessThan(.0001f));
            int seed101 = Object.FindFirstObjectByType<SeededMapGenerator>().Plan.Seed;
            Assert.That(seed101, Is.EqualTo(101));
        }

        [UnityTest]
        public IEnumerator AllFourSurvivorsPlayAbilityHurtAndDeathCuesOnce()
        {
            var settings = Resources.Load<PlayerAudioSettings>("CargoSquadPlayerAudio");
            foreach (int role in new[] { 0, 1, 2, 3 })
            {
                yield return LoadSeeded(101 + role);
                foreach (var wolf in Object.FindObjectsByType<MutatedWolfAI>(FindObjectsSortMode.None)) wolf.enabled = false;
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter(role); selection.StartSelectedCharacter();
                var carrier = Object.FindFirstObjectByType<CargoInteractor>();
                var body = carrier.GetComponent<Rigidbody>();
                var audio = carrier.GetComponent<PlayerAudio>();
                var ability = carrier.GetComponent<CharacterAbility>();
                var health = carrier.GetComponent<Health>();
                health.ResetMaximum(100000f);
                Assert.That(carrier.GetComponents<PlayerAudio>().Length, Is.EqualTo(1));
                for (int i = 0; i < 4; i++) yield return null;

                GameObject wall = null;
                if (role == 0)
                {
                    // A wall 1.2 m ahead: the shoulder bash stops early and plays its impact once.
                    Vector3 forward = Vector3.ProjectOnPlane(Object.FindFirstObjectByType<CharacterSelection>().ActiveVisual.transform.forward, Vector3.up).normalized;
                    wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.transform.position = body.position + forward * 1.6f + Vector3.up * .5f;
                    wall.transform.rotation = Quaternion.LookRotation(forward);
                    wall.transform.localScale = new Vector3(3f, 3f, .3f);
                    Physics.SyncTransforms();
                }
                Assert.That(ability.TryActivate(), Is.True, "Existing ability activates");
                yield return null; yield return null;
                Assert.That(audio.AbilityCuesPlayed, Is.EqualTo(1));
                var voice = Field<AudioSource>(audio, "abilityVoice");
                if (role == 0)
                {
                    yield return Until(() => audio.AbilityImpactsPlayed == 1, 2f, "bash impact cue");
                    Assert.That(voice.clip, Is.SameAs(settings.heavyBashImpact));
                    yield return AssertOutput(voice, "bash impact");
                    yield return new WaitForSecondsRealtime(.5f);
                    Assert.That(audio.AbilityImpactsPlayed, Is.EqualTo(1), "One impact per bash");
                    Object.Destroy(wall);
                }
                else
                {
                    Assert.That(voice.clip, Is.SameAs(role == 1 ? settings.medicSecondWind : role == 2 ? settings.scoutReconScan : settings.navyOverdrive));
                    yield return AssertOutput(voice, "survivor ability " + role);
                }
                Assert.That(audio.AbilityCuesPlayed, Is.EqualTo(1), "Cooldown ticking down never retriggers");

                // A burst of hits in one frame plays one hurt cue; the throttle reopens afterwards.
                for (int i = 0; i < 5; i++) health.ApplyDamage(1f);
                Assert.That(audio.HurtsPlayed, Is.EqualTo(1));
                var feedback = Field<AudioSource>(audio, "feedback");
                Assert.That(feedback.clip, Is.SameAs(settings.hurt));
                yield return AssertOutput(feedback, "hurt cue");
                yield return new WaitForSecondsRealtime(settings.hurtInterval + .05f);
                health.ApplyDamage(1f);
                Assert.That(audio.HurtsPlayed, Is.EqualTo(2));

                // The killing blow plays death (not hurt) once.
                health.ApplyDamage(health.Maximum);
                Assert.That(audio.DeathsPlayed, Is.EqualTo(1));
                Assert.That(audio.HurtsPlayed, Is.EqualTo(2));
                Assert.That(feedback.clip, Is.SameAs(settings.death));
                health.ApplyDamage(10f);
                Assert.That(audio.DeathsPlayed, Is.EqualTo(1));
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AllFourProductionWeaponsAndFootstepsReachAudioOutput()
        {
            var keyboard = Add<Keyboard>(); var mouse = Add<Mouse>();
            for (int role = 0; role < 4; role++)
            {
                yield return LoadSeeded(101 + role);
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter(role); selection.StartSelectedCharacter();
                Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero });
                yield return new WaitForSeconds(.7f);
                var carrier = Object.FindFirstObjectByType<CargoInteractor>();
                var gun = carrier.GetComponent<PlayerWeapon>();
                Assert.That(gun.Definition.fireClip, Is.Not.Null);
                Assert.That(gun.TryFire(), Is.True, "Production weapon " + role);
                yield return AssertOutput(Field<AudioSource>(gun, "audioSource"), "production fire " + role);
                var body = carrier.GetComponent<Rigidbody>();
                var start = body.position;
                var steps = Field<AudioSource>(carrier.GetComponent<PlayerAudio>(), "steps");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return Until(() => steps.isPlaying, 3f, "grounded footsteps " + role);
                Assert.That(Vector3.ProjectOnPlane(body.position - start, Vector3.up).magnitude, Is.GreaterThan(1));
                yield return AssertOutput(steps, "production footsteps " + role);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ScoutReviewFiringPlaysTheReferencedClipAndSurvivorCues()
        {
            var keyboard = Add<Keyboard>(); var mouse = Add<Mouse>();
            EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/Scout_Recon_Review.unity", new LoadSceneParameters());
            yield return null; yield return null;
            var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
            var gun = preview.GetComponent<ScoutReviewBurstWeapon>();
            var audio = preview.GetComponent<ReviewSurvivorAudio>();
            Assert.That(audio, Is.Not.Null);
            Assert.That(preview.GetComponents<ReviewSurvivorAudio>().Length, Is.EqualTo(1));
            var pistol = AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/_CargoSquad/Characters/Survivors/Scout/Weapons/ScoutPistol.asset");
            Assert.That(gun.Ammunition.fireClip, Is.SameAs(pistol.fireClip));
            Assert.That(gun.Status, Does.StartWith("SMG "), "Label comes from the referenced definition");

            Vector2 aim = preview.View.WorldToScreenPoint(preview.Scout.transform.position + Vector3.up * 1.15f + Vector3.right * 5);
            for (int frame = 0; frame < 4; frame++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = aim, buttons = 1 });
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = aim });
            yield return Until(() => gun.Shots >= 3, 2f, "three-round burst");
            Assert.That(gun.FireCuesPlayed, Is.EqualTo(gun.Shots), "Every round plays the fire clip");
            yield return AssertOutput(gun.Voice, "Scout fire");

            // Recon scan (Q), footsteps (D), hit (H) and death (X) each use existing review actions.
            yield return new WaitForSecondsRealtime(.6f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            yield return Until(() => audio.AbilityCuesPlayed == 1, 1f, "recon scan cue");
            yield return Hold(keyboard, Key.D, 1.5f);
            Assert.That(audio.StepsPlayed, Is.GreaterThan(0), "footsteps from real displacement");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.H)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            Assert.That(audio.HurtsPlayed, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.7f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.X)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            Assert.That(audio.DeathsPlayed, Is.EqualTo(1));
            int steps = audio.StepsPlayed;
            yield return Hold(keyboard, Key.D, 1f);
            Assert.That(audio.StepsPlayed, Is.EqualTo(steps), "No footsteps while down");
        }

        [UnityTest]
        public IEnumerator NavyReviewKeepsRifleAudioAndAddsAbilityAndSurvivorCues()
        {
            var keyboard = Add<Keyboard>(); var mouse = Add<Mouse>();
            EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/NavySoldier_Review.unity", new LoadSceneParameters());
            yield return null; yield return null;
            var navy = Object.FindFirstObjectByType<NavySoldierReviewInput>();
            var audio = navy.GetComponent<ReviewSurvivorAudio>();
            Assert.That(audio, Is.Not.Null);
            var rifle = Field<WeaponDefinition>(navy, "rifle");
            Assert.That(AssetDatabase.GetAssetPath(rifle.fireClip), Does.EndWith("RifleFire.wav"));
            var preview = navy.GetComponent<ScoutReconPreview>();
            Vector2 aim = preview.View.WorldToScreenPoint(preview.Scout.transform.position + Vector3.up * 1.15f + preview.Scout.transform.forward * 5);
            for (int frame = 0; frame < 6; frame++) { InputSystem.QueueStateEvent(mouse, new MouseState { position = aim, buttons = 1 }); yield return null; }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = aim }); yield return null;
            Assert.That(navy.Shots, Is.GreaterThan(0));
            yield return AssertOutput(Field<AudioSource>(navy, "audioSource"), "Navy rifle fire");

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            yield return Until(() => audio.AbilityCuesPlayed == 1, 1f, "overdrive cue");
            Assert.That(navy.Unlimited, Is.True);
            yield return Hold(keyboard, Key.W, 1.5f);
            Assert.That(audio.StepsPlayed, Is.GreaterThan(0), "Navy footsteps from real displacement");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.H)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            Assert.That(audio.HurtsPlayed, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.7f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.X)); yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
            Assert.That(audio.DeathsPlayed, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SeededMissionEnemiesUseTheirAudioProfiles()
        {
            yield return LoadSeeded(303);
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            var spawned = SpawnAudioEnemies();
            yield return null;
            var wolf = spawned.Select(e => e.GetComponent<MutatedWolfAI>()).First(e => e);
            var expected = new Dictionary<MonoBehaviour, string>
            {
                { wolf, "MutatedWolf" },
                { Object.FindFirstObjectByType<ArmoredCreatureAI>(), "ArmoredCreature" },
                { Object.FindFirstObjectByType<AcidSpitterAI>(), "AcidSpitter" },
            };
            foreach (var pair in expected)
            {
                Assert.That(pair.Key, Is.Not.Null, pair.Value);
                var audio = pair.Key.GetComponent<EnemyAudio>();
                Assert.That(audio && audio.Profile && audio.Profile.name == pair.Value, Is.True, pair.Value + " profile");
                var p = audio.Profile;
                Assert.That(p.footstepRecording && p.primaryAttack.clip && p.hurt.clip && p.death.clip, Is.True, pair.Value);
                if (pair.Value != "MutatedWolf") Assert.That(p.secondaryAttack.clip, Is.Not.Null, pair.Value);
                Assert.That(pair.Key.GetComponents<AudioSource>().Length, Is.EqualTo(3), pair.Value + " three voices");
            }
            var spitter = (AcidSpitterAI)expected.Keys.First(k => k is AcidSpitterAI);
            var spitterAudio = spitter.GetComponent<EnemyAudio>();
            int before = spitterAudio.HurtsPlayed;
            for (int i = 0; i < 4; i++) spitter.GetComponent<Health>().ApplyDamage(1f);
            Assert.That(spitterAudio.HurtsPlayed, Is.EqualTo(before + 1), "One hurt per volley in the seeded mission");
        }

        static EnemyAudio[] SpawnAudioEnemies()
        {
            var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
            director.EndRound();
            // The merged mission spawns encounters after deployment; it has no three fixed enemies to enumerate.
            return director.Entries.Select((entry, i) =>
            {
                var instance = Object.Instantiate(entry.prefab, new Vector3(-1.5f + 1.5f * i, 0, -5), Quaternion.identity);
                return instance.GetComponent<EnemyAudio>();
            }).ToArray();
        }

        /// <summary>Records the real mixed output at the AudioListener.</summary>
        sealed class MixTap : MonoBehaviour
        {
            readonly List<float> left = new List<float>();
            public bool Recording;
            void OnAudioFilterRead(float[] data, int channels)
            {
                if (!Recording) return;
                lock (left) for (int i = 0; i < data.Length; i += channels) left.Add(data[i]);
            }
            public IEnumerator Record(float seconds, float[][] result)
            {
                lock (left) left.Clear();
                Recording = true; yield return new WaitForSecondsRealtime(seconds); Recording = false;
                lock (left) result[0] = left.ToArray();
            }
        }
        static float Db(double linear) => (float)(20 * System.Math.Log10(System.Math.Max(linear, 1e-9)));
        static float RmsDb(float[] x) => Db(System.Math.Sqrt(x.Average(v => (double)v * v)));
        static float PeakDb(float[] x) => Db(x.Max(v => Mathf.Abs(v)));
        static void Solo(System.Func<AudioSource, bool> audible)
        { foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) s.mute = !audible(s); }

        [UnityTest]
        public IEnumerator MixCaptureKeepsAmbienceCleanAndLocalAndMonsterStackBelowClipping()
        {
            yield return LoadSeeded(101);
            var selection = Object.FindFirstObjectByType<CharacterSelection>(); selection.SelectCharacter(0); selection.StartSelectedCharacter();
            var tap = Object.FindFirstObjectByType<AudioListener>().gameObject.AddComponent<MixTap>();
            var body = Object.FindFirstObjectByType<CargoInteractor>().GetComponent<Rigidbody>();
            var enemies = SpawnAudioEnemies();
            yield return null;
            foreach (var enemy in enemies) enemy.gameObject.SetActive(false);
            var scape = Object.FindFirstObjectByType<IndustrialSoundscape>(); var capture = new float[1][];
            void MoveTo(Vector3 p) { body.position = p; body.transform.position = p; body.linearVelocity = Vector3.zero; }
            MoveTo(new Vector3(-24, 1, -17)); yield return new WaitForSecondsRealtime(1f);
            Solo(s => s.loop); yield return tap.Record(1f, capture);
            Assert.That(capture[0].Length, Is.GreaterThan(0), "Audio DSP capture is running");
            Assert.That(RmsDb(capture[0]), Is.LessThan(-70), "No global or distant loops at deployment");
            MoveTo(new Vector3(0, 1, 0)); yield return new WaitForSecondsRealtime(.5f);
            yield return tap.Record(1f, capture);
            Assert.That(RmsDb(capture[0]), Is.LessThan(-70), "Map centre is silent");
            var helipad = Object.FindFirstObjectByType<SeededMapGenerator>().ExtractionGroup.position;
            MoveTo(helipad + new Vector3(-3, 1, 1)); yield return new WaitForSecondsRealtime(3.5f);
            Solo(s => s == scape.Helicopter.Source); yield return tap.Record(1f, capture);
            Assert.That(RmsDb(capture[0]), Is.GreaterThan(-65), "Positive control: local helicopter reaches real DSP output");

            // Three monsters beside the survivor, every cue at once (the worst-case stack), against the shotgun's peak.
            MoveTo(new Vector3(0, 1, -7)); yield return new WaitForSecondsRealtime(.5f);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic; var type = typeof(EnemyAudio);
            for (int i = 0; i < enemies.Length; i++)
            {
                var enemy = enemies[i]; enemy.gameObject.SetActive(true);
                foreach (var behaviour in enemy.GetComponents<Behaviour>()) if (behaviour != enemy && !(behaviour is AudioSource)) behaviour.enabled = false;
                enemy.transform.position = new Vector3(-1.5f + 1.5f * i, 0, -5);
            }
            yield return null;
            Solo(s => enemies.Any(e => e && s.transform.IsChildOf(e.transform)) || s.name.EndsWith("Death Audio"));
            var peaks = new List<float>();
            foreach (string cue in new[] { "PlayPrimary", "PlaySecondary" })
            {
                foreach (var enemy in enemies) type.GetMethod(cue, flags).Invoke(enemy, null);
                yield return tap.Record(2.5f, capture); peaks.Add(PeakDb(capture[0]));
            }
            foreach (var enemy in enemies) type.GetMethod("OnDamaged", flags).Invoke(enemy, new object[] { null, Vector3.up });
            yield return tap.Record(2f, capture); peaks.Add(PeakDb(capture[0]));
            tap.Recording = true;
            foreach (var enemy in enemies) type.GetMethod("OnDied", flags).Invoke(enemy, null);
            yield return null; Solo(s => s.name.EndsWith("Death Audio"));
            yield return tap.Record(3f, capture); peaks.Add(PeakDb(capture[0]));
            var weapon = body.GetComponentInChildren<PlayerWeapon>();
            Solo(s => s.transform.IsChildOf(body.transform));
            typeof(PlayerWeapon).GetMethod("Play", flags).Invoke(weapon, new object[] { weapon.Definition.fireClip });
            yield return tap.Record(1.2f, capture); float shotgun = PeakDb(capture[0]);
            Debug.Log("[MixCapture] monster stack peaks (attack, secondary, hurt, death) " + string.Join(", ", peaks.Select(p => p.ToString("0.0"))) + " dBFS; shotgun peak " + shotgun.ToString("0.0"));
            foreach (float peak in peaks)
            {
                Assert.That(peak, Is.LessThan(-6f), "Three monsters at once never approach clipping");
                Assert.That(peak, Is.GreaterThan(-40f), "Monsters remain clearly audible");
                Assert.That(peak - shotgun, Is.LessThan(10f), "Even the three-monster stack stays close to a single shotgun shot");
            }
        }
    }
}
#endif
