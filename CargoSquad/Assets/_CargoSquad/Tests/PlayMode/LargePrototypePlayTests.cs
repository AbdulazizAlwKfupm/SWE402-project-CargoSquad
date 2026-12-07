#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class LargePrototypePlayTests
    {
        const string ScenePath="Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        const string Captures="ValidationResults/LargePrototype1B";
        static readonly System.Collections.Generic.List<string> pathEvidence=new System.Collections.Generic.List<string>();
        Keyboard keyboard;
        CargoInteractor carrier;
        CargoExtraction mission;
        Rigidbody body;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if(keyboard!=null) InputSystem.RemoveDevice(keyboard);
            Time.timeScale=1; yield return null;
        }
        IEnumerator Load()
        {
            // These tests validate the hand-authored baseline (fixed straight routes, cargo in warehouse-01). The certified
            // fallback A seed reproduces that baseline exactly; normal seeds deliberately rearrange the yard.
            DeploymentSeeds.ResetSession();
            DeploymentSeeds.ReplayNextForDebug(unchecked((int)SeededLayoutPlanner.FallbackPrefix));
            EditorSceneManager.LoadSceneInPlayMode(ScenePath,new LoadSceneParameters());
            yield return null; yield return null;
            carrier=Object.FindFirstObjectByType<CargoInteractor>();
            mission=Object.FindFirstObjectByType<CargoExtraction>();
            body=carrier.GetComponent<Rigidbody>();
            keyboard=InputSystem.AddDevice<Keyboard>();
        }
        [UnityTest]
        public IEnumerator StartupNavigationAndAlternateRoutesAreValid()
        {
            yield return Load();pathEvidence.Clear();
            Assert.That(Time.timeScale,Is.Zero);
            Assert.That(Object.FindFirstObjectByType<CharacterSelection>().HasStarted,Is.False);
            Assert.That(Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<MutatedWolfAI>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<ArmoredCreatureAI>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<AcidSpitterAI>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            foreach(var agent in Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None)) Assert.That(agent.isOnNavMesh,Is.True,agent.name);
            Path(Object.FindFirstObjectByType<MutatedWolfAI>().transform.position,new Vector3(16,0,8),false);
            Path(Object.FindFirstObjectByType<ArmoredCreatureAI>().transform.position,new Vector3(-18,0,7.5f),false);
            Path(Object.FindFirstObjectByType<AcidSpitterAI>().transform.position,new Vector3(23,0,10.5f),false);
            var route=Object.FindFirstObjectByType<LargePrototypeLayout>().CargoRoute;
            for(int i=1;i<route.Length;i++) Path(route[i-1],route[i]);
            Path(new Vector3(-8,0,-7),new Vector3(-8,0,20));
            Path(new Vector3(7.5f,0,-7),new Vector3(7.5f,0,20));
            Path(new Vector3(-8,0,20.5f),new Vector3(7.5f,0,20.5f));
            foreach(float x in new[]{-9.4f,-6.6f})Path(new Vector3(x,0,-7),new Vector3(x,0,18.5f));
            foreach(float x in new[]{6.5f,8.5f})Path(new Vector3(x,0,-7),new Vector3(x,0,18.5f));
            foreach(float z in new[]{-8.4f,-5.6f})Path(new Vector3(-22,0,z),new Vector3(20,0,z));
            foreach(float x in new[]{-1.4f,1.4f})Path(new Vector3(x,0,-7),new Vector3(x,0,11.3f));
            Directory.CreateDirectory(Captures);
            File.WriteAllLines(Captures+"/navigation-routes.csv",new[]{"from_x;from_z;to_x;to_z;complete_path;ray_blocked;ray_normal_squared;max_corner_deviation"}.Concat(pathEvidence));
            // Boundary sections must stop a player capsule from leaving all four edges.
            foreach(var p in new[]{new Vector3(0,1,-23.7f),new Vector3(0,1,23.7f),new Vector3(-29.7f,1,0),new Vector3(29.7f,1,0)})
                Assert.That(Physics.OverlapSphere(p,.2f).Any(c=>!c.isTrigger),Is.True,"Boundary at "+p);
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            yield return new WaitForSeconds(2);
            Assert.That(body.GetComponent<CargoSquad.Combat.Health>().Current,Is.EqualTo(body.GetComponent<CargoSquad.Combat.Health>().Maximum),"Safe deployment");
            foreach(var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r.enabled))
                foreach(var material in renderer.sharedMaterials)
                    Assert.That(material && material.shader && material.shader.isSupported && material.shader.name!="Hidden/InternalErrorShader",Is.True,"Runtime material: "+renderer.name);
            yield return Capture("01-deployment",false);
            yield return Capture("02-overview",true);
        }
        static void Path(Vector3 a,Vector3 b,bool straight=true)
        {
            Assert.That(NavMesh.SamplePosition(a,out var from,.5f,NavMesh.AllAreas),Is.True,a.ToString());
            Assert.That(NavMesh.SamplePosition(b,out var to,.5f,NavMesh.AllAreas),Is.True,b.ToString());
            var path=new NavMeshPath();
            Assert.That(NavMesh.CalculatePath(from.position,to.position,NavMesh.AllAreas,path),Is.True);
            Assert.That(path.status,Is.EqualTo(NavMeshPathStatus.PathComplete),a+" -> "+b);
            if(straight)
            {
                var axis=Vector3.ProjectOnPlane(to.position-from.position,Vector3.up);
                float deviation=path.corners.Max(c=>Vector3.Cross(Vector3.ProjectOnPlane(c-from.position,Vector3.up),axis).magnitude/Mathf.Max(.01f,axis.magnitude));
                bool rayBlocked=NavMesh.Raycast(from.position,to.position,out var hit,NavMesh.AllAreas);
                // The original map also reports a zero-normal ray hit on an internal seam despite a straight complete path.
                // Conversely polygon A* can choose a detour even when the ray proves the direct passage is clear.
                bool internalSeam=rayBlocked && hit.normal.sqrMagnitude<.0001f && deviation<.1f;
                pathEvidence.Add(System.FormattableString.Invariant($"{a.x};{a.z};{b.x};{b.z};true;{rayBlocked};{hit.normal.sqrMagnitude};{deviation}"));
                Assert.That(!rayBlocked || internalSeam,Is.True,"Blocked straight passage "+a+" -> "+b+" at "+hit.position);
            }
        }
        [UnityTest] public IEnumerator HeavyWalksCargoRouteAndExtracts()=>Carry(0);
        [UnityTest] public IEnumerator MedicWalksCargoRouteAndExtracts()=>Carry(1);
        IEnumerator Carry(int role)
        {
            yield return Load();
            var selection=Object.FindFirstObjectByType<CharacterSelection>();
            selection.SelectCharacter(role);selection.StartSelectedCharacter();
            yield return null;
            var cargo=Object.FindFirstObjectByType<CargoItem>();
            yield return Walk(new Vector2(-24,-7));
            yield return Walk(new Vector2(0,-7));
            yield return Walk(new Vector2(0,11.7f));
            yield return Capture(role==0?"03-heavy-warehouse":"06-medic-warehouse",false);
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
            Assert.That(carrier.CarriedCargo,Is.SameAs(cargo));
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture(role==0?"04-heavy-carry":"07-medic-carry",false);
            yield return Walk(new Vector2(0,-7));
            Assert.That(carrier.CarriedCargo,Is.SameAs(cargo),"Clear warehouse entrance");
            yield return Walk(new Vector2(20,-7));
            yield return Capture(role==0?"05-heavy-extraction-approach":"08-medic-extraction-approach",false);
            yield return Walk(new Vector2(20,1));
            yield return Walk(new Vector2(24,1));
            yield return null;yield return null;
            Assert.That(mission.Result.Outcome,Is.EqualTo(MissionOutcome.CargoRecovered));
            Assert.That(cargo.IsDelivered,Is.True);
            Assert.That(Object.FindFirstObjectByType<MissionResultPanel>().Visible,Is.True);
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture(role==0?"heavy-result":"medic-result",false);
        }
        IEnumerator Walk(Vector2 target)
        {
            float until=Time.realtimeSinceStartup+35;
            while(!mission.IsComplete && Vector2.Distance(new Vector2(body.position.x,body.position.z),target)>.18f)
            {
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(until),"Blocked on route to "+target+" at "+body.position);
                var d=target-new Vector2(body.position.x,body.position.z);
                Key x=d.x>0?Key.D:Key.A, z=d.y>0?Key.W:Key.S;
                InputSystem.QueueStateEvent(keyboard,Mathf.Abs(d.x)>.14f && Mathf.Abs(d.y)>.14f?new KeyboardState(x,z):new KeyboardState(Mathf.Abs(d.x)>Mathf.Abs(d.y)?x:z));
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
        }
        [UnityTest]
        public IEnumerator ZoneReviewsAndExtractionSightlineRemainClear()
        {
            yield return Load();
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            yield return null;yield return null;
            var layout=Object.FindFirstObjectByType<LargePrototypeLayout>();
            foreach(var zone in layout.Zones)
                yield return Capture("zone-"+zone.id,false,zone.reviewFocus,zone.id=="helicopter-extraction"?13.5f:zone.id=="enemy-encounter"?8.5f:zone.id=="warehouse-storage"?11:zone.id=="deployment-security"?10:10.5f);
            var camera=Camera.main;var follow=camera.GetComponent<TopDownCameraFollow>();
            var extractionCentre=Object.FindFirstObjectByType<SeededMapGenerator>().ExtractionGroup.position;
            follow.enabled=false;camera.transform.position=extractionCentre+new Vector3(0,22,-22);camera.transform.LookAt(extractionCentre);
            var marker=Object.FindFirstObjectByType<CargoSquad.Visuals.ExtractionMarker>();
            var label=marker.GetComponentInChildren<TMPro.TMP_Text>();label.ForceMeshUpdate();
            yield return null;
            var point=label.rectTransform.TransformPoint(label.rectTransform.rect.center);
            var viewport=camera.WorldToViewportPoint(point);
            Assert.That(viewport.x,Is.InRange(.1f,.9f));Assert.That(viewport.y,Is.InRange(.1f,.9f));
            foreach(float offset in new[]{-.35f,0,.35f})
            {
                var target=point+camera.transform.right*offset;
                var ray=new Ray(camera.transform.position,(target-camera.transform.position).normalized);
                float distance=Vector3.Distance(camera.transform.position,target);
                foreach(var module in Object.FindObjectsByType<EnvironmentModule>(FindObjectsSortMode.None))
                foreach(var renderer in module.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(module.ModuleId=="industrial.helicopter.v1")continue; // The hovering aircraft intentionally shares the extraction centre.
                    if(!renderer.enabled || renderer.GetComponent<TMPro.TMP_Text>() || renderer.sharedMaterials.Any(m=>m && m.renderQueue>=3000))continue;
                    if(renderer.bounds.IntersectRay(ray,out float hit))
                        Assert.That(hit,Is.GreaterThanOrEqualTo(distance-.2f),"EXTRACT obscured by "+module.name+"/"+renderer.name);
                }
            }
        }

        [UnityTest]
        public IEnumerator NormalFollowingCameraRecordsStableFloorDuringMovement()
        {
            yield return Load();Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            yield return Walk(new Vector2(-24,-7));yield return Walk(new Vector2(-15,-7));
            var camera=Camera.main;var follow=camera.GetComponent<TopDownCameraFollow>();
            var canvases=Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.isRootCanvas && c.renderMode!=RenderMode.WorldSpace).ToArray();
            var enabled=canvases.Select(c=>c.enabled).ToArray();
            var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;float oldDelta=Time.captureDeltaTime;
            var rt=new RenderTexture(960,600,24);var frame=new Texture2D(960,600,TextureFormat.RGB24,false);
            var values=new System.Collections.Generic.List<float>();var start=camera.transform.position;
            Directory.CreateDirectory(Captures+"/comfort-frames");
            try
            {
                foreach(var c in canvases)c.enabled=false;
                Time.captureDeltaTime=1f/30;camera.targetTexture=rt;
                for(int i=0;i<90;i++)
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(i<45?Key.D:Key.A));
                    yield return null;
                    Assert.That(follow.enabled,Is.True);camera.Render();RenderTexture.active=rt;
                    frame.ReadPixels(new Rect(0,0,960,600),0,0);frame.Apply();
                    File.WriteAllBytes(Captures+"/comfort-frames/"+i.ToString("D4")+".png",frame.EncodeToPNG());
                    float luma=0;
                    for(int probe=0;probe<9;probe++)
                    {
                        var pixel=camera.WorldToScreenPoint(new Vector3(-13.7f+probe*.18f,.01f,-10.8f));
                        var color=frame.GetPixelBilinear(pixel.x/960,pixel.y/600);
                        luma+=(color.r*.2126f+color.g*.7152f+color.b*.0722f)/9;
                    }
                    values.Add(luma);
                    if(i==44)Assert.That(Vector3.Distance(start,camera.transform.position),Is.GreaterThan(2),"Actual camera movement");
                }
                File.WriteAllLines(Captures+"/floor-probes.csv",new[]{"frame,mean_luminance"}.Concat(values.Select((v,i)=>i+","+v.ToString("F6",System.Globalization.CultureInfo.InvariantCulture))));
                float relativeVariation=(values.Max()-values.Min())/Mathf.Max(.001f,values.Average());
                File.WriteAllText(Captures+"/floor-comfort.txt","90 frames at 30 Hz; fixed world-space floor probes; relative luminance range="+relativeVariation.ToString("F5"));
                Assert.That(relativeVariation,Is.LessThan(.12f),"Floor sampling should remain stable while the camera follows");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());Time.captureDeltaTime=oldDelta;
                camera.targetTexture=oldTarget;RenderTexture.active=oldActive;
                for(int i=0;i<canvases.Length;i++)if(canvases[i])canvases[i].enabled=enabled[i];
                Object.Destroy(frame);Object.Destroy(rt);
            }
        }
        internal static IEnumerator Capture(string name,bool overview,Vector3? focus=null,float reviewSize=10.5f)
        {
            var camera=Camera.main;var follow=camera.GetComponent<TopDownCameraFollow>();
            var pos=camera.transform.position;var rotation=camera.transform.rotation;float size=camera.orthographicSize;
            bool wasFollowing=follow.enabled;
            var canvases=Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.isRootCanvas && c.renderMode!=RenderMode.WorldSpace).ToArray();
            var modes=canvases.Select(c=>c.renderMode).ToArray();var views=canvases.Select(c=>c.worldCamera).ToArray();
            var distances=canvases.Select(c=>c.planeDistance).ToArray();var enabled=canvases.Select(c=>c.enabled).ToArray();
            var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;
            var rt=new RenderTexture(1600,1000,24);Texture2D image=null;
            try
            {
                if(overview || focus.HasValue)
                {
                    follow.enabled=false;
                    var target=focus ?? Vector3.zero;
                    camera.transform.position=target+(overview?new Vector3(0,53,-53):new Vector3(0,22,-22));
                    camera.transform.LookAt(target);camera.orthographicSize=overview?21.5f:reviewSize;
                    foreach(var c in canvases)c.enabled=false;
                }
                camera.targetTexture=rt;
                foreach(var c in canvases){c.renderMode=RenderMode.ScreenSpaceCamera;c.worldCamera=camera;c.planeDistance=1;}
                yield return null;yield return null;Canvas.ForceUpdateCanvases();
                camera.Render();RenderTexture.active=rt;
                image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();
                Directory.CreateDirectory(Captures);File.WriteAllBytes(Captures+"/"+name+".png",image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=oldTarget;RenderTexture.active=oldActive;Object.Destroy(rt);if(image)Object.Destroy(image);
                camera.transform.SetPositionAndRotation(pos,rotation);camera.orthographicSize=size;follow.enabled=wasFollowing;
                for(int i=0;i<canvases.Length;i++)if(canvases[i]){canvases[i].renderMode=modes[i];canvases[i].worldCamera=views[i];canvases[i].planeDistance=distances[i];canvases[i].enabled=enabled[i];}
            }
        }
    }
}
#endif
