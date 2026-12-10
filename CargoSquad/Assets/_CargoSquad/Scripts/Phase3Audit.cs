using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace CargoSquad.Validation
{
    /// <summary>
    /// Opt-in standalone QA. Nothing is instantiated during ordinary play.
    /// Always uses a disposable save; never reads or resets the player's bunker.
    /// Captures and profiling run separately so disk capture cannot skew timings.
    /// </summary>
    public sealed class Phase3Audit : MonoBehaviour
    {
        string mode, output;
        Keyboard keyboard;
        Mouse mouse;
        CharacterSelection selection;
        PlayerController player;
        Rigidbody body;
        PlayerWeapon weapon;
        string stage = "Loading";
        readonly List<string> checks = new List<string>();
        readonly List<string> errors = new List<string>();
        readonly List<string> timings = new List<string>();
        readonly List<string> frames = new List<string>();
        readonly List<float> audio = new List<float>();
        readonly object audioLock = new object();
        int channels = 2, frameNumber;
        float nextCapture, videoStart;
        bool recording;
        Texture2D image;
        RenderTexture capture;
        ProfilerRecorder main, render, gc;
        readonly List<Health> targets = new List<Health>(32);
        Scenario scenario;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--phase3-audit");
            if (index < 0 || index + 1 >= args.Length) return;
            int dest = Array.IndexOf(args, "--phase3-output");
            string folder = dest >= 0 && dest + 1 < args.Length ? args[dest + 1] : "Phase3Audit";
            Directory.CreateDirectory(folder);
            BunkerRepository.FilePathOverride = Path.Combine(Path.GetFullPath(folder), "disposable-save-" + Guid.NewGuid() + ".json");
            var go = new GameObject("Opt-in Phase 3 QA");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<Phase3Audit>();
            runner.mode = args[index + 1]; runner.output = Path.GetFullPath(folder);
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string text, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(type + ": " + text + "\n" + trace);
        }

        IEnumerator Start()
        {
            foreach (var device in InputSystem.devices)
                if (device.native && device.enabled) InputSystem.DisableDevice(device);
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent(); keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero });
            Cursor.lockState = CursorLockMode.None;
            Application.runInBackground = true;
            // Uncapped measurement is explicit and limited to this opt-in process.
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            File.WriteAllText(Path.Combine(output, "hardware.json"), JsonUtility.ToJson(new Hardware
            {
                unity = Application.unityVersion, os = SystemInfo.operatingSystem,
                cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
                graphicsAPI = SystemInfo.graphicsDeviceType.ToString(), ramMB = SystemInfo.systemMemorySize,
                vramMB = SystemInfo.graphicsMemorySize, width = Screen.width, height = Screen.height,
                development = Debug.isDebugBuild, captureNeedsVFlip = SystemInfo.graphicsUVStartsAtTop
            }, true));
            timings.Add("stage,frame_ms,main_thread_ms,render_thread_ms,gc_bytes");
            yield return WaitScene();
            scenario = new Scenario
            {
                seed = FindFirstObjectByType<SeededMapGenerator>().Plan.Seed,
                orthographic = Camera.main.orthographic, mode = mode
            };
            SaveScenario();
            if (mode == "demo")
            {
                capture = new RenderTexture(Screen.width, Screen.height, 0);
                image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                Directory.CreateDirectory(Path.Combine(output, "frames"));
                videoStart = Time.realtimeSinceStartup; recording = true;
                StartCoroutine(RecordFrames());
                stage = "Bunker - four actual holographic heads";
                yield return new WaitForSecondsRealtime(4);
                for (int role = 0; role < 4; role++)
                {
                    if (role > 0) { yield return Reload(); yield return new WaitForSecondsRealtime(1); }
                    yield return Deploy(role);
                    FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                    stage = selection.SelectedName + " - walk, sprint, weapon, ability";
                    yield return Drive(1.2f, Key.W);
                    yield return Drive(1.2f, Key.S, Key.LeftShift);
                    yield return Drive(.3f);
                    weapon.AimAtScreen(Camera.main.WorldToScreenPoint(player.transform.position + Vector3.right * 6));
                    for (int i = 0; i < 3; i++) { weapon.TryFire(); yield return new WaitForSecondsRealtime(.45f); }
                    weapon.TryReload();
                    yield return new WaitForSecondsRealtime(2);
                    yield return Drive(.1f, Key.Q);
                    yield return Drive(1.4f);
                    Check(selection.SelectedName + " deployed; own model/controller; root motion off", !selection.ActiveVisual.Animator.applyRootMotion);
                }
                yield return Reload(); yield return Deploy(0);
                FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                var cargo = FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                stage = "Cargo - approach, real pickup, carry, extraction";
                // Reposition only between demo sequences; pickup/delivery use production rules.
                body.position = cargo.transform.position + Vector3.back * 1.1f + Vector3.up * .8f;
                body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(1);
                yield return Drive(.15f, Key.E); yield return Drive(3);
                bool held = player.GetComponent<CargoInteractor>().CarriedCargo == cargo;
                Check("Real E pickup", held);
                if (held)
                {
                    yield return Drive(1, Key.S);
                    var extraction = FindFirstObjectByType<CargoExtraction>();
                    var center = extraction.GetComponent<BoxCollider>().bounds.center;
                    body.position = new Vector3(center.x, 1, center.z);
                    body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(3);
                    Check("Production primary extraction", extraction.Result.Outcome == MissionOutcome.CargoRecovered);
                }
                recording = false;
                yield return new WaitForSecondsRealtime(.2f);
                File.WriteAllLines(Path.Combine(output, "frames.csv"), frames);
                WriteAudio();
            }
            else
            {
                yield return Deploy(3);
                main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
                render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread");
                gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                yield return new WaitForSecondsRealtime(4);
                stage = "live_baseline";
                yield return Sample(15, false);
                var director = FindFirstObjectByType<EnemySpawnDirector>();
                for (int i = 0; i < 6; i++) { director.TrySpawnOne(); yield return null; }
                stage = "live_combat";
                yield return Sample(20, true);
                scenario.survived = !player.GetComponent<Health>().IsDead;
                checks.Add("INFO Stationary combat ended with survivor " + (scenario.survived ? "alive" : "dead; sample stops at death, no invulnerability"));
                Check("Live performance frames recorded", timings.Count > 100);
                SaveScenario();
                main.Dispose(); render.Dispose(); gc.Dispose();
                File.WriteAllLines(Path.Combine(output, "frames-profile.csv"), timings);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "profile-scene.png"));
                yield return new WaitForSecondsRealtime(1);
            }
            File.WriteAllLines(Path.Combine(output, "checks.txt"), checks);
            File.WriteAllLines(Path.Combine(output, "errors.txt"), errors);
            File.WriteAllText(Path.Combine(output, "complete.txt"), "Completed " + mode + "; errors=" + errors.Count);
            InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(mouse);
            Application.Quit(errors.Count == 0 && !checks.Any(c => c.StartsWith("FAIL")) ? 0 : 1);
        }

        IEnumerator WaitScene()
        {
            float timeout = Time.realtimeSinceStartup + 60;
            while (!(selection = FindFirstObjectByType<CharacterSelection>()) && Time.realtimeSinceStartup < timeout) yield return null;
            yield return null; yield return null;
            player = FindFirstObjectByType<PlayerController>();
            body = player.GetComponent<Rigidbody>(); weapon = player.GetComponent<PlayerWeapon>();
            AudioListener.volume = .8f; // Process-only capture level; never write PlayerPrefs.
            var generator = FindFirstObjectByType<SeededMapGenerator>();
            while (!generator.NavigationReady && Time.realtimeSinceStartup < timeout) yield return null;
            var listener = FindFirstObjectByType<AudioListener>();
            if (listener && mode == "demo") listener.gameObject.AddComponent<Phase3AudioTap>().Owner = this;
            Check("Four selectable survivors", selection.SurvivorCount == 4);
            Check("Navigation ready", FindFirstObjectByType<SeededMapGenerator>().NavigationReady);
        }
        IEnumerator Reload()
        {
            Keys(); Time.timeScale = 1;
            SceneManager.LoadScene(0);
            yield return null; yield return WaitScene();
        }
        IEnumerator Deploy(int role)
        {
            selection.SelectCharacter(role);
            if(mode=="demo")
            {
                var bay=selection.BasePreview.Room.Find(selection.GetName(role)+" Hologram Bay");
                selection.BasePreview.View.transform.position=bay.position+new Vector3(0,1.65f,1.05f);
                float until=Time.realtimeSinceStartup+4;
                while(!selection.HasStarted && Time.realtimeSinceStartup<until)yield return null;
            }
            else selection.StartSelectedCharacter();
            yield return null; yield return null;
            Check("Deploy " + role, selection.HasStarted);
            yield return new WaitForSecondsRealtime(.5f);
        }
        IEnumerator Drive(float seconds, params Key[] keys)
        {
            Keys(keys); yield return new WaitForSecondsRealtime(seconds); Keys(); yield return null;
        }
        void Keys(params Key[] keys) { keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
        void Check(string name, bool pass) { checks.Add((pass ? "PASS " : "FAIL ") + name); Debug.Log(checks.Last()); }

        IEnumerator Sample(float seconds, bool firing)
        {
            var samples = new List<SampleRow>(32768);
            float until = Time.realtimeSinceStartup + seconds, nextShot = 0;
            double previous = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartup < until && !player.GetComponent<Health>().IsDead)
            {
                if (firing && Time.time > nextShot)
                {
                    var director = FindFirstObjectByType<EnemySpawnDirector>();
                    director.GetActiveEnemies(targets);
                    Vector3 aim = player.transform.position + Vector3.forward * 5;
                    float nearest = float.PositiveInfinity;
                    foreach (var target in targets)
                    {
                        float distance = (target.transform.position - player.transform.position).sqrMagnitude;
                        if (distance < nearest) { nearest = distance; aim = target.transform.position; }
                    }
                    weapon.AimAtScreen(Camera.main.WorldToScreenPoint(aim));
                    if (!weapon.TryFire()) weapon.TryReload();
                    nextShot = Time.time + .2f;
                }
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                samples.Add(new SampleRow { frame = (now - previous) * 1000,
                    main = main.Valid ? main.LastValue / 1e6 : -1,
                    render = render.Valid ? render.LastValue / 1e6 : -1,
                    gc = gc.Valid ? gc.LastValue : -1 });
                previous = now;
            }
            // Format only after measurement; no per-frame string/CSV allocations in the sample loop.
            foreach (var sample in samples)
                timings.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:F4},{2:F4},{3:F4},{4}",
                    stage, sample.frame, sample.main, sample.render, sample.gc));
        }
        struct SampleRow { public double frame, main, render; public long gc; }

        IEnumerator RecordFrames()
        {
            while (recording)
            {
                yield return new WaitForEndOfFrame();
                float now = Time.realtimeSinceStartup;
                if (now < nextCapture) continue;
                nextCapture = now + 1f / 24;
                ScreenCapture.CaptureScreenshotIntoRenderTexture(capture);
                var old = RenderTexture.active; RenderTexture.active = capture;
                image.ReadPixels(new Rect(0, 0, capture.width, capture.height), 0, 0); image.Apply(); RenderTexture.active = old;
                string name = "frame-" + (frameNumber++).ToString("D5") + ".jpg";
                File.WriteAllBytes(Path.Combine(output, "frames", name), image.EncodeToJPG(85));
                frames.Add((now - videoStart).ToString("F4", CultureInfo.InvariantCulture) + "," + name + ",\"" + stage.Replace("\"", "\"\"") + "\"");
            }
        }
        public void AudioSamples(float[] data, int count)
        {
            if (!recording) return;
            lock (audioLock) { channels = count; audio.AddRange(data); }
        }
        void WriteAudio()
        {
            lock (audioLock)
            {
                using var writer = new BinaryWriter(File.Create(Path.Combine(output, "demo-audio.wav")));
                int bytes = audio.Count * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1);
                writer.Write((short)channels); writer.Write(AudioSettings.outputSampleRate);
                writer.Write(AudioSettings.outputSampleRate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
                foreach (float value in audio) writer.Write((short)(Mathf.Clamp(value, -1, 1) * 32767));
            }
        }
        [Serializable] class Hardware
        {
            public string unity, os, cpu, gpu, graphicsAPI;
            public int ramMB, vramMB, width, height;
            public bool development, captureNeedsVFlip;
        }
        void SaveScenario() => File.WriteAllText(Path.Combine(output,"scenario.json"),JsonUtility.ToJson(scenario,true));
        [Serializable] class Scenario { public int seed; public bool orthographic, survived; public string mode; }
    }
    public sealed class Phase3AudioTap : MonoBehaviour
    {
        public Phase3Audit Owner;
        void OnAudioFilterRead(float[] data, int channels) => Owner?.AudioSamples(data, channels);
    }
}
