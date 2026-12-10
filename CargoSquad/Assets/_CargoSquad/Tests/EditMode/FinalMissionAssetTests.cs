using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CargoSquad.Tests
{
    /// <summary>Final mission integration: build entry, approved audio preservation and the new clip set.</summary>
    public sealed class FinalMissionAssetTests
    {
        const string Root = "Assets/_CargoSquad/";
        const string SeededScene = Root + "Scenes/Main/IndustrialExpansionLargePrototype.unity";

        [Test]
        public void SeededMissionIsTheStartupBuildSceneAndOriginalScenesArePreserved()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.That(scenes.Length, Is.EqualTo(3));
            Assert.That(scenes[0].path, Is.EqualTo(SeededScene));
            Assert.That(scenes[0].enabled, Is.True);
            Assert.That(scenes[0].guid.ToString(), Is.EqualTo("f432f07f8f1664a35bf1b6491f1c3ad5"));
            Assert.That(scenes.Select(s => s.path), Has.None.EqualTo(Root + "Scenes/Main/IndustrialExpansion.unity"),
                "The seeded mission replaces the old expansion entry.");
            Assert.That(scenes[1].path, Is.EqualTo(Root + "Scenes/Testing/SampleScene.unity"));
            Assert.That(scenes[2].path, Is.EqualTo(Root + "Scenes/Main/IndustrialDistrict.unity"));
            Assert.That(AssetDatabase.AssetPathToGUID(Root + "Scenes/Main/IndustrialExpansion.unity"), Is.EqualTo("48ba53069d09e482b975707a90fee9a1"));
            Assert.That(AssetDatabase.AssetPathToGUID(Root + "Scenes/Main/IndustrialDistrict.unity"), Is.EqualTo("9f777dc0629e92c4c9e625f3eea3e227"));
        }

        [TestCase("Characters/Survivors/Medic/Audio/StunFire.wav", "f23087286b5aa79d8c1cf5646798a2f75ad0a17313eddd3143a5967943a4b850")]
        [TestCase("Characters/Survivors/Medic/Audio/StunReload.wav", "105e3c9ca72be61be81b7dd33636cb2577e204700a6d7e42015d8c8aa483fe29")]
        [TestCase("Characters/Survivors/Heavy/Audio/ShotgunFire.wav", "db0e7e28d1e726b760792f0a85b56cace6994eba320f16d75db52b55fbbb4f9e")]
        [TestCase("Characters/Survivors/Heavy/Audio/ShotgunShellInsert.wav", "b5f191a6d3a0dc44875036f4d3a2c0f73ed0a584d37cacb46d6ca2aa2234cb04")]
        [TestCase("Characters/Survivors/Heavy/Audio/ShotgunRack.wav", "2f68ec3b139f8c93dfb9169ec6d249eab687fb4579fe43457b67a3e0434700a7")]
        [TestCase("Characters/Survivors/NavySoldier/Audio/RifleFire.wav", "0428783f587bb17269fae66dd294402890fd65d2c894e55b4dd3e7a20b9734db")]
        [TestCase("Characters/Survivors/NavySoldier/Audio/RifleReload.wav", "eded597daaa313be8b9e076b5a7d812644fb698101c5f5cb9e273a58d4c4ab68")]
        [TestCase("Characters/Survivors/Scout/Audio/PistolFire.wav", "f7c591f74380f1e5f59fd4f87d4546b0fb328a776691f68578d31c56ff3fa5b1")]
        [TestCase("Audio/Clips/DryFire.wav", "145aef64dd15249568b959e09a410e3204df6c0e1fd0e1a03df90c770bad5b44")]
        public void ApprovedWeaponAudioIsByteIdentical(string path, string sha256)
        {
            using var hash = SHA256.Create();
            string actual = string.Concat(hash.ComputeHash(File.ReadAllBytes(Root + path)).Select(b => b.ToString("x2")));
            Assert.That(actual, Is.EqualTo(sha256), path);
        }

        [Test]
        public void ApprovedWeaponReferencesAreUnchangedAndScoutReviewMatchesItsData()
        {
            WeaponDefinition Load(string path) => AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Root + path);
            var shotgun = Load("Characters/Survivors/Heavy/Weapons/HeavyShotgun.asset");
            Assert.That(AssetDatabase.GetAssetPath(shotgun.fireClip), Does.EndWith("ShotgunFire.wav"));
            Assert.That(AssetDatabase.GetAssetPath(shotgun.shellInsertClip), Does.EndWith("ShotgunShellInsert.wav"));
            Assert.That(AssetDatabase.GetAssetPath(shotgun.reloadFinishClip), Does.EndWith("ShotgunRack.wav"));
            Assert.That(shotgun.reloadClip, Is.Null);
            var medic = Load("Characters/Survivors/Medic/Weapons/MedicStun.asset");
            Assert.That(AssetDatabase.GetAssetPath(medic.fireClip), Does.EndWith("StunFire.wav"));
            Assert.That(AssetDatabase.GetAssetPath(medic.reloadClip), Does.EndWith("StunReload.wav"));
            var rifle = Load("Characters/Survivors/NavySoldier/Weapons/NavyRifle.asset");
            Assert.That(AssetDatabase.GetAssetPath(rifle.fireClip), Does.EndWith("RifleFire.wav"));
            Assert.That(AssetDatabase.GetAssetPath(rifle.reloadClip), Does.EndWith("RifleReload.wav"));

            var pistol = Load("Characters/Survivors/Scout/Weapons/ScoutPistol.asset");
            var review = Load("Characters/Survivors/Scout/Weapons/ScoutReviewSMG.asset");
            Assert.That(review.displayName, Is.EqualTo("SMG"));
            Assert.That(review.coneAngle, Is.EqualTo(20f), "Matches the review weapon's existing burst cone.");
            Assert.That(pistol.displayName, Is.EqualTo("PISTOL"));
            Assert.That(pistol.coneAngle, Is.EqualTo(18f), "Production pistol data is unchanged.");
            foreach (var (a, b, label) in new[] {
                (review.damage, pistol.damage, "damage"),
                (review.reloadDuration, pistol.reloadDuration, "reload"), (review.volume, pistol.volume, "volume"),
                ((float)review.magazineCapacity, (float)pistol.magazineCapacity, "magazine"),
                ((float)review.reserveAmmunition, (float)pistol.reserveAmmunition, "reserve") })
                Assert.That(a, Is.EqualTo(b), label + " stays identical to the data the review used before");
            Assert.That(review.fireClip, Is.SameAs(pistol.fireClip));
            Assert.That(review.range, Is.EqualTo(4.5f), "Approved SMG review range; legacy pistol remains 8m.");
            Assert.That(pistol.range, Is.EqualTo(8f));
            var gameplay = Load("Characters/Survivors/Scout/Weapons/ScoutGameplaySMG.asset");
            Assert.That(gameplay.magazineCapacity, Is.EqualTo(16), "Latest teammate magazine-capacity update.");
            Assert.That(gameplay.burstCount, Is.EqualTo(3));
            Assert.That(review.reloadClip, Is.SameAs(pistol.reloadClip));
            Assert.That(review.emptyClip, Is.SameAs(pistol.emptyClip));
            string scene = File.ReadAllText(Root + "Scenes/Preview/Survivors/Scout_Recon_Review.unity");
            Assert.That(scene, Does.Contain(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(review))));
        }

        [Test]
        public void NewSurvivorAndEnvironmentClipsAreAssignedAndTechnicallySound()
        {
            var player = Resources.Load<PlayerAudioSettings>("CargoSquadPlayerAudio");
            foreach (var clip in new[] { player.hurt, player.death, player.heavyBash, player.heavyBashImpact,
                         player.medicSecondWind, player.scoutReconScan, player.navyOverdrive })
            {
                Assert.That(clip, Is.Not.Null);
                Assert.That(clip.frequency, Is.EqualTo(44100), clip.name);
                Assert.That(clip.channels, Is.EqualTo(1), clip.name);
                Assert.That(clip.length, Is.InRange(.3f, 1.2f), clip.name);
            }
            Assert.That(player.hurtVolume, Is.InRange(.1f, .4f));
            Assert.That(player.deathVolume, Is.InRange(.1f, .45f));
            Assert.That(player.abilityVolume, Is.InRange(.1f, .4f));

            var scape = Resources.Load<IndustrialSoundscapeSettings>(IndustrialSoundscapeSettings.ResourceKey);
            Assert.That(scape, Is.Not.Null);
            Assert.That(scape.ambienceBed, Is.Null, "Global ambience is retired.");
            Assert.That(scape.helicopterLoop && scape.helicopterLoop.length >= 5f, Is.True);
            Assert.That(scape.bedVolume, Is.LessThanOrEqualTo(.12f), "Bed stays quiet under gameplay cues.");
            Assert.That(scape.helicopterVolume, Is.LessThanOrEqualTo(.35f));
            Assert.That(scape.helicopterMaxDistance, Is.GreaterThan(scape.helicopterMinDistance));
            Assert.That(scape.resultLevel, Is.LessThan(scape.selectionLevel));
            string[] catalogue = AssetDatabase.FindAssets("t:Prefab", new[] { Root + "Environment/IndustrialExpansion/Prefabs" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<EnvironmentModule>().ModuleId).ToArray();
            Assert.That(catalogue.Length, Is.EqualTo(31));
            Assert.That(catalogue, Does.Contain(scape.helicopterModuleId));
            Assert.That(scape.machinery.Length, Is.GreaterThanOrEqualTo(2));
            foreach (var emitter in scape.machinery)
            {
                Assert.That(catalogue, Does.Contain(emitter.moduleId));
                Assert.That(emitter.clip, Is.Not.Null, emitter.moduleId);
                Assert.That(emitter.volume, Is.LessThanOrEqualTo(.35f), emitter.moduleId);
                Assert.That(emitter.maxDistance, Is.GreaterThan(emitter.minDistance), emitter.moduleId);
            }
            foreach (var loop in new[] { scape.helicopterLoop }.Concat(scape.machinery.Select(m => m.clip)))
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(loop));
                Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), loop.name);
                Assert.That(loop.loadState == AudioDataLoadState.Loaded || loop.preloadAudioData, Is.True, loop.name);
            }
        }

        [Test]
        public void EverySelectedClipHasASourceRecord()
        {
            string records = File.ReadAllText(Root + "Audio/Licenses/SelectedClips.json");
            foreach (string clip in new[] { "SurvivorHurt", "SurvivorDeath", "HeavyBashWhoosh", "HeavyBashImpact", "MedicSecondWind",
                         "ScoutReconScan", "NavyOverdrive", "HelicopterRotorLoop", "IndustrialAmbienceLoop", "PowerHumLoop",
                         "ServiceMachineryLoop" })
                Assert.That(records, Does.Contain("\"" + clip + "\""), clip);
            Assert.That(File.Exists(Root + "Audio/Licenses/FinalPassAudio-CC0.txt"), Is.True);
        }

        [Test]
        public void SeededMissionHasExactlyOneSoundscape()
        {
            string scene = File.ReadAllText(SeededScene);
            string script = AssetDatabase.AssetPathToGUID(Root + "Environment/IndustrialExpansion/Scripts/IndustrialSoundscape.cs");
            Assert.That(scene.Split(new[] { "guid: " + script }, System.StringSplitOptions.None).Length - 1, Is.EqualTo(1));
        }

        [Test]
        public void MonsterCuesAreRebalancedBelowWeaponsWithoutChangingTimingOrAttenuation()
        {
            // Manual review: the monsters dominated the mix (stacked cue peaks reached -2 dBFS). Each profile is scaled by one
            // factor so its loudest cue peaks near -20 dBFS, beside the -20 dBFS weapon peaks; relative importance is unchanged.
            var expected = new (string name, float step, float primary, float secondary, float hurt, float death, float primaryStart, float secondaryStart)[] {
                ("ArmoredCreature", .054f, .089f, .101f, .071f, .101f, .62f, 1.25f),
                ("MutatedWolf", .049f, .123f, .115f, .098f, .131f, 0f, 0f),
                ("AcidSpitter", .052f, .105f, .097f, .089f, .122f, 1.05f, .12f) };
            foreach (var e in expected)
            {
                var profile = Resources.Load<CargoSquad.AI.EnemyAudioProfile>("EnemyAudio/" + e.name);
                Assert.That(profile, Is.Not.Null, e.name);
                Assert.That(profile.footstepVolume, Is.EqualTo(e.step).Within(.0005f), e.name + " footsteps");
                Assert.That(profile.primaryAttack.volume, Is.EqualTo(e.primary).Within(.0005f), e.name + " primary attack");
                Assert.That(profile.secondaryAttack.volume, Is.EqualTo(e.secondary).Within(.0005f), e.name + " secondary attack");
                Assert.That(profile.hurt.volume, Is.EqualTo(e.hurt).Within(.0005f), e.name + " hurt");
                Assert.That(profile.death.volume, Is.EqualTo(e.death).Within(.0005f), e.name + " death");
                foreach (var cue in new[] { profile.primaryAttack, profile.secondaryAttack, profile.hurt, profile.death })
                    Assert.That(cue.volume, Is.GreaterThan(profile.footstepVolume).And.LessThanOrEqualTo(.14f), e.name + ": cues stay above steps and well below the old levels");
                Assert.That(profile.primaryAttack.startAt, Is.EqualTo(e.primaryStart), e.name + ": attack timing unchanged");
                Assert.That(profile.secondaryAttack.startAt, Is.EqualTo(e.secondaryStart), e.name + ": attack timing unchanged");
                Assert.That(profile.minDistance, Is.EqualTo(31f)); Assert.That(profile.maxDistance, Is.EqualTo(52f));
            }
        }

        [Test]
        public void GlobalBedIsRemovedAndEnvironmentalLoopsHaveShortRangesAndCleanSeams()
        {
            var scape = Resources.Load<IndustrialSoundscapeSettings>(IndustrialSoundscapeSettings.ResourceKey);
            Assert.That(scape.ambienceBed, Is.Null); Assert.That(scape.bedVolume, Is.Zero);
            Assert.That(scape.helicopterMaxDistance, Is.LessThanOrEqualTo(12f));
            foreach (var emitter in scape.machinery) Assert.That(emitter.maxDistance, Is.LessThanOrEqualTo(4.5f));
            foreach (var clip in new[] { scape.helicopterLoop }.Concat(scape.machinery.Select(e => e.clip)).Distinct())
            {
                var data = new float[clip.samples]; Assert.That(clip.GetData(data, 0), Is.True);
                float largestStep = 0; double energy = 0, steps = 0;
                for (int i = 1; i < data.Length; i++)
                {
                    float step = data[i] - data[i-1]; largestStep = Mathf.Max(largestStep, Mathf.Abs(step));
                    energy += data[i] * data[i]; steps += step * step;
                }
                Assert.That(Mathf.Abs(data[0]-data[data.Length-1]), Is.LessThanOrEqualTo(largestStep+.00004f), clip.name + " seamless loop");
                Assert.That(System.Math.Sqrt(steps/energy), Is.LessThan(.04), clip.name + " low-frequency tonal signal");
            }
        }
    }
}
