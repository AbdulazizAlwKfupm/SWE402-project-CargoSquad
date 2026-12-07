#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
    public sealed class SecretCargoPuzzleTests
    {
        SecretCargoPuzzle puzzle;PlayerController player;CharacterSelection selection;Keyboard keyboard;Gamepad pad;
        [UnitySetUp]public IEnumerator Load()
        {
            BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Puzzle-test-"+Guid.NewGuid()+".json");
            DeploymentSeeds.ReplayNextForDebug(202);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
            selection=Object.FindFirstObjectByType<CharacterSelection>();selection.StartSelectedCharacter();
            foreach(var panel in Object.FindObjectsByType<MissionResultPanel>(FindObjectsSortMode.None))panel.enabled=false;
            Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();player=Object.FindFirstObjectByType<PlayerController>();
            keyboard=InputSystem.AddDevice<Keyboard>();pad=InputSystem.AddDevice<Gamepad>();
            var body=player.GetComponent<Rigidbody>();body.position=puzzle.InteractionPoint+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return null;yield return null;
            Assert.That(puzzle.Reward.gameObject.activeSelf,Is.False);Assert.That(puzzle.Unlocked,Is.False);
        }
        [UnityTearDown]public IEnumerator Cleanup(){if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);if(pad!=null && pad.added)InputSystem.RemoveDevice(pad);Time.timeScale=1;yield return null;}
        IEnumerator Press(GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));yield return null;yield return null;
            InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;
        }
        [UnityTest]public IEnumerator WrongCodeResetsAndOneCacheUnlocksAndExtracts()
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));yield return null;yield return null;InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
            Assert.That(puzzle.PanelOpen,Is.True);Assert.That(Time.timeScale,Is.Zero);Assert.That(player.GetComponent<CargoInteractor>().CarriedCargo,Is.Null);
            puzzle.Close();foreach(int slot in new[]{0,1,2,3})Assert.That(puzzle.CollectFragment(slot),Is.True);Assert.That(puzzle.Open(),Is.True);
            puzzle.EnterDigit((puzzle.Code[0]-'0'+1)%10);for(int i=1;i<4;i++)puzzle.EnterDigit(puzzle.Code[i]-'0');Assert.That(puzzle.SubmitCode(),Is.False);
            foreach(char digit in puzzle.Code)puzzle.EnterDigit(digit-'0');Assert.That(puzzle.SubmitCode(),Is.True);
            Assert.That(puzzle.Unlocked,Is.True);Assert.That(puzzle.UnlockCount,Is.EqualTo(1));Assert.That(puzzle.Reward.gameObject.activeSelf,Is.True);Assert.That(puzzle.SubmitCode(),Is.False);
            puzzle.Close();yield return null;
            var cargo=puzzle.Reward;var body=player.GetComponent<Rigidbody>();body.position=cargo.transform.position+Vector3.back*1.1f+Vector3.up*.75f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));yield return null;yield return null;InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
            Assert.That(player.GetComponent<CargoInteractor>().CarriedCargo,Is.SameAs(cargo));
            var extraction=Object.FindFirstObjectByType<CargoExtraction>();var center=extraction.GetComponent<BoxCollider>().bounds.center;body.position=new Vector3(center.x,1,center.z);body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForSeconds(.25f);
            Assert.That(cargo.IsDelivered,Is.True);Assert.That(extraction.IsComplete,Is.False,"Reserve cache does not replace the primary mission cargo.");
            Assert.That(selection.GetComponent<BunkerSession>().SharedStorage.ammo,Is.EqualTo(48));
            Assert.That(puzzle.Open(),Is.False);Assert.That(puzzle.UnlockCount,Is.EqualTo(1));
        }
        [UnityTest]public IEnumerator ControllerSquareCrossNavigationAndCircleWorkWithoutCargoActions()
        {
            yield return Press(GamepadButton.West);Assert.That(puzzle.PanelOpen,Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("1"));
            yield return Press(GamepadButton.South);Assert.That(puzzle.Entry,Is.EqualTo("1"));
            yield return Press(GamepadButton.DpadRight);Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("2"));
            yield return Press(GamepadButton.East);Assert.That(puzzle.PanelOpen,Is.False);Assert.That(Time.timeScale,Is.GreaterThan(0));Assert.That(player.GetComponent<CargoInteractor>().CarriedCargo,Is.Null);
        }
    }
}
#endif
