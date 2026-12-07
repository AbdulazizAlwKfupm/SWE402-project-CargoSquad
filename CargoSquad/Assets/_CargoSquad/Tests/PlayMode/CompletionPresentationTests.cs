#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using TMPro;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
    public sealed class CompletionPresentationTests
    {
        [UnityTest]public IEnumerator FourHeadsServicesAndAllAbilityDisplaysAreReadable()
        {
            BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"UI-test-"+Guid.NewGuid()+".json");
            DeploymentSeeds.ReplayNextForDebug(303);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
            var selection=Object.FindFirstObjectByType<CharacterSelection>();var bunker=selection.GetComponent<BunkerSession>();
            Assert.That(selection.SurvivorCount,Is.EqualTo(4));Capture(selection.BasePreview.View,"bunker-four-survivors.png",1280,800);
            Capture(selection.BasePreview.View,"bunker-800.png",800,600);Capture(selection.BasePreview.View,"bunker-1080.png",1920,1080);
            foreach(var text in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))Assert.That(Regex.IsMatch(text.text,@"(?i)task\s*\d|phase\s*\d|prototype|review|TODO"),Is.False,text.text);
            bunker.OpenStorage();yield return null;Capture(selection.BasePreview.View,"survivor-storage.png",1280,800);bunker.CloseStorage();
            selection.SelectCharacter(3);selection.StartSelectedCharacter();yield return null;yield return null;Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
            var hud=Object.FindFirstObjectByType<SurvivorHud>();Assert.That(hud.GetComponentsInChildren<TMP_Text>().Single(t=>t.name=="Armor").gameObject.activeSelf,Is.True);
            Assert.That(hud.GetComponentsInChildren<Button>().Length,Is.EqualTo(3));Assert.That(hud.Portrait.SourceHeadName,Is.EqualTo("Head"));
            Capture(Camera.main,"navy-resource-hud.png",1280,800);
            foreach(SurvivorKind kind in Enum.GetValues(typeof(SurvivorKind)))
            {
                hud.AbilityIcon.SetState(kind,.5f,false);hud.AbilityIcon.Rebuild(CanvasUpdate.PreRender);var mesh=hud.AbilityIcon.canvasRenderer.GetMesh();Assert.That(mesh.vertexCount,Is.GreaterThan(10));
            }
            Time.timeScale=1;
        }
        internal static void Capture(Camera view,string name,int width,int height)
        {
            const string folder="ValidationResults/EventPolish/Screenshots";Directory.CreateDirectory(folder);
            var canvases=Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.isRootCanvas && c.isActiveAndEnabled && c.renderMode!=RenderMode.WorldSpace).ToArray();
            var modes=canvases.Select(c=>c.renderMode).ToArray();var cameras=canvases.Select(c=>c.worldCamera).ToArray();var distances=canvases.Select(c=>c.planeDistance).ToArray();
            var target=new RenderTexture(width,height,24);target.Create();var oldTarget=view.targetTexture;var oldActive=RenderTexture.active;int oldMask=view.cullingMask;float oldFov=view.fieldOfView;view.cullingMask|=1<<5;view.targetTexture=target;
            var preview=Object.FindFirstObjectByType<BaseCharacterSelection>();if(preview && view==preview.View)preview.RefreshProjection();
            foreach(var canvas in canvases){canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=view;canvas.planeDistance=view.nearClipPlane+.02f;}Canvas.ForceUpdateCanvases();view.Render();RenderTexture.active=target;
            var texture=new Texture2D(width,height,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();File.WriteAllBytes(Path.Combine(folder,name),texture.EncodeToPNG());
            RenderTexture.active=oldActive;view.targetTexture=oldTarget;view.cullingMask=oldMask;view.fieldOfView=oldFov;
            for(int i=0;i<canvases.Length;i++){canvases[i].renderMode=modes[i];canvases[i].worldCamera=cameras[i];canvases[i].planeDistance=distances[i];}
            Object.Destroy(texture);target.Release();Object.Destroy(target);
        }
    }
}
#endif
