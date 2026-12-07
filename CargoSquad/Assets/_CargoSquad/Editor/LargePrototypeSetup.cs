using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.Visuals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CargoSquad.Editor
{
    /// <summary>Creates/rebuilds only large-prototype outputs. Never saves source scenes, shared art or build settings.</summary>
    public static partial class LargePrototypeSetup
    {
        public const string ScenePath = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        public const string PrefabPath = "Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs";
        const string Source = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansion.unity";
        const string Art = "Assets/_CargoSquad/Environment/IndustrialExpansion/";
        static Scene scene;
        static Transform modules;
        static Material steel, trim, yellow;

        [MenuItem("Cargo Squad/Maps/Create Large Fixed Prototype (Phase 1B)")]
        public static void Create() => Build(false);

        [MenuItem("Cargo Squad/Maps/Rebuild Large Prototype Only (Phase 1B)")]
        public static void Rebuild() => Build(true);

        static void Build(bool rebuild)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            if (!rebuild && (File.Exists(ScenePath) || AssetDatabase.IsValidFolder(PrefabPath)))
                throw new InvalidOperationException("Prototype outputs already exist. Use Rebuild with the review scene closed.");
            PrepareRebuild(rebuild);
            var previous = SceneManager.GetActiveScene();
            try
            {
                if (File.Exists(ScenePath))
                {
                    File.Copy(Source, ScenePath, true); // The existing destination .meta/GUID stays intact.
                    AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
                }
                else if (!AssetDatabase.CopyAsset(Source, ScenePath)) throw new IOException("Scene copy failed.");
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                if (!AssetDatabase.IsValidFolder(PrefabPath)) AssetDatabase.CreateFolder(Art.TrimEnd('/'), "Prefabs");
                steel = Material("Dark Galvanized Steel"); trim = Material("Galvanized Trim"); yellow = Material("Worn Safety Yellow");
                var old = Root("Industrial Expansion Sample").transform;
                var warehouse = old.Find("Warehouse - Open Roof");
                var yard = old.Find("Nearby Industrial Yard");
                var container = Children(yard).First(t => t.name == "Corrugated Shipping Container" && t.position.x < 0);
                var pallet = Children(yard).First(t => t.name == "Palletized Freight");
                var barrier = Children(yard).First(t => t.name == "Concrete Traffic Barrier");
                var lamp = Children(yard).First(t => t.name == "Yard Floodlight Pole");
                var heli = old.Find("Helicopter Placeholder - Visual Only");
                var warehouseModule = Clone(warehouse);
                WarehouseCargoBay(warehouseModule.transform);
                warehouseModule.transform.Find(CargoBayGroup).localPosition = V(0,0,6); // Save re-centres children by the pivot.
                Save(warehouseModule, "Warehouse", "industrial.warehouse.v1", V(0,0,6), new Vector3(11,5,10), false,
                    Socket("south-entry", V(0,0,-4.6f), Vector3.back, 4.8f), Socket("cargo", WarehouseCargo, Vector3.back, CargoBaySize));
                Save(Clone(container), "ContainerStorage", "industrial.container.v1", Vector3.zero, V(3,3,6), false,
                    Socket("service", V(0,0,-3.5f), Vector3.back, 3));
                var freight = Group("CargoYard");
                CopyInto(pallet, freight, V(-2.5f,0,0)); CopyInto(pallet, freight, V(2.5f,0,0));
                Save(freight.gameObject, "CargoYard", "industrial.cargo-yard.v1", Vector3.zero, V(8,3,4), false,
                    Socket("front", V(0,0,-2), Vector3.back, 4));
                var cover = Group("CoverBarrierCluster");
                CopyInto(barrier, cover, V(0,0,0)); CopyInto(pallet, cover, V(2.7f,0,1.8f));
                Save(cover.gameObject, "CoverBarrierCluster", "industrial.cover.v1", V(1,0,1), V(7,3,5), false,
                    Socket("bypass", V(-3.5f,0,0), Vector3.left, 3));
                var lampModule = Clone(lamp);
                var lampBase = lampModule.AddComponent<BoxCollider>(); lampBase.center = V(0,.22f,0); lampBase.size = V(.65f,.44f,.65f);
                var lampMast = lampModule.AddComponent<BoxCollider>(); lampMast.center = V(0,2.25f,0); lampMast.size = V(.15f,4,.15f);
                Save(lampModule, "Lamp", "industrial.lamp.v1", Vector3.zero, V(2,5,2), false,
                    Socket("service", V(0,0,-1), Vector3.back, 1));
                Save(Clone(heli), "HelicopterVisual", "industrial.helicopter.v1", Vector3.zero, V(10,9,12), true,
                    Socket("hover-anchor", Vector3.zero, Vector3.down, 5));
                var pipes = Group("PipeService");
                foreach (var t in Children(yard).Where(t => t.name.StartsWith("Pipe ") || t.name == "Industrial Service Pipe"))
                {
                    var copy = Object.Instantiate(t.gameObject, pipes); copy.transform.position = t.position - V(6.85f,0,8.8f);
                    copy.transform.rotation = t.rotation;
                }
                // Decorative round pipes get one static box envelope understood by EnemyNavigation.
                var pipeBox = pipes.gameObject.AddComponent<BoxCollider>(); pipeBox.center = V(0,1.5f,0); pipeBox.size = V(3.4f,3,1.5f);
                Save(pipes.gameObject, "PipeService", "industrial.service.v1", Vector3.zero, V(4,3.5f,2), false,
                    Socket("maintenance", V(0,0,-1.5f), Vector3.back, 3));
                Save(Fence(false), "Fence", "industrial.fence.v1", Vector3.zero, V(6,3,.6f), false,
                    Socket("west", V(-3,0,0), Vector3.left, 0), Socket("east", V(3,0,0), Vector3.right, 0));
                Save(Fence(true), "Gate", "industrial.gate.v1", Vector3.zero, V(6,3,3.5f), false,
                    Socket("passage", Vector3.zero, Vector3.forward, 5));
                var extraction = Group("ExtractionPresentation");
                foreach (var t in Children(yard).Where(t => t.name.StartsWith("Extraction Bay") || t.name.StartsWith("Inset ") || t.name == "EXTRACTION"))
                {
                    var copy = Object.Instantiate(t.gameObject, extraction); copy.transform.position = t.position - V(11,0,-3);
                    copy.transform.rotation = t.rotation;
                }
                var spill = old.Find("Extraction Cyan Spill");
                if (spill) CopyInto(spill, extraction, V(0,1.5f,0));
                Save(extraction.gameObject, "ExtractionPresentation", "industrial.extraction-presentation.v1", Vector3.zero, V(6,5,8), true,
                    Socket("mission-trigger", Vector3.zero, Vector3.left, 4));

                BuildVariety();

                // Preserve the approved scene lighting and atmosphere, remapping only its scene light references below.
                var atmosphere = old.Find("Industrial Atmosphere");
                atmosphere.SetParent(null, true); atmosphere.position += V(0,0,6);
                var apron = Clone(yard.Find("Exterior Ground Apron - Visual")); apron.transform.position = V(0,-.065f,0); apron.name = "Exterior Apron - Visual Only";
                Object.DestroyImmediate(old.gameObject);
                modules = Group("Phase 1 Fixed Modules");
                PlaceVariety();
                // 60 x 48 m perimeter. Gate replaces one internal fence segment, never opens the boundary.
                for (int i=0;i<10;i++)
                {
                    Place("Fence", "south-"+i, V(-27+i*6,0,-23.7f));
                    Place("Fence", "north-"+i, V(-27+i*6,0,23.7f));
                }
                for (int i=0;i<8;i++)
                {
                    Place("Fence", "west-"+i, V(-29.7f,0,-21+i*6),90);
                    Place("Fence", "east-"+i, V(29.7f,0,-21+i*6),90);
                }
                AddMarkings();
                var ground = Root("Ground"); ground.transform.localScale = V(60,1,48);
                Root("PlayerPlaceholder").transform.position = V(-24,1,-17);
                Root("CargoPlaceholder").transform.position = V(0,.225f,13.4f);
                Root("ExtractionPlaceholder").transform.position = V(24,1,-7);
                var marker = All<ExtractionMarker>().Single(); marker.transform.position = V(24,0,-7);
                var follow = All<TopDownCameraFollow>().Single();
                var followData = new SerializedObject(follow);
                var area = (BoxCollider)followData.FindProperty("playArea").objectReferenceValue;
                if (area && area != ground.GetComponent<BoxCollider>())
                {
                    area.transform.position = V(0,-.5f,0); area.transform.localScale = Vector3.one; area.center = Vector3.zero; area.size = V(60,1,48);
                }
                var spawn = Root("Mutated Wolf V2 Spawn").transform; spawn.position = V(22,0,8);
                spawn.Find("Wolf Patrol 1").position = V(22,0,8);
                spawn.Find("Wolf Patrol 2").position = V(16,0,8);
                spawn.Find("Wolf Patrol 3").position = V(18,0,18);
                All<ArmoredCreatureAI>().Single().transform.position = V(-21,0,7);
                All<AcidSpitterAI>().Single().transform.position = V(23,0,17);
                var effects = atmosphere.GetComponent<IndustrialAtmosphereVfx>();
                if (effects)
                {
                    var data = new SerializedObject(effects); var lights = data.FindProperty("lights");
                    var warm = modules.GetComponentsInChildren<Light>().Where(l => l.name == "Warm Pool of Light").ToArray();
                    for (int i=0;i<lights.arraySize;i++) lights.GetArrayElementAtIndex(i).FindPropertyRelative("light").objectReferenceValue = warm[i];
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                var layout = modules.gameObject.AddComponent<LargePrototypeLayout>();
                layout.Configure(new[] {
                    Reserve("deployment", LargePrototypeLayout.ReservationKind.Deployment,V(-24,1,-17),V(8,2,8)),
                    Reserve("deployment-access", LargePrototypeLayout.ReservationKind.Corridor,V(-24,1,-11),V(4,2,6)),
                    Reserve("primary-cargo", LargePrototypeLayout.ReservationKind.Cargo,V(0,1,13.4f),V(3,2,3)),
                    Reserve("extraction", LargePrototypeLayout.ReservationKind.Extraction,V(24,1,-7),V(6,2,6)),
                    Reserve("south-spine", LargePrototypeLayout.ReservationKind.Corridor,V(-3,1,-7),V(48,2,4)),
                    Reserve("warehouse-spine", LargePrototypeLayout.ReservationKind.Corridor,V(0,1,2),V(3.8f,2,22)),
                    Reserve("west-bypass", LargePrototypeLayout.ReservationKind.Corridor,V(-8,1,5),V(4,2,28)),
                    Reserve("east-bypass", LargePrototypeLayout.ReservationKind.Corridor,V(7.5f,1,5),V(3,2,28)),
                    Reserve("north-crossing", LargePrototypeLayout.ReservationKind.Corridor,V(0,1,20.5f),V(20,2,3)),
                    Reserve("west-encounter", LargePrototypeLayout.ReservationKind.Encounter,V(-21,1,7),V(8,2,6)),
                    Reserve("east-encounter", LargePrototypeLayout.ReservationKind.Encounter,V(23,1,17),V(8,2,8)) },
                    new[] { V(-24,0,-17),V(-24,0,-7),V(0,0,-7),V(0,0,11.7f),V(0,0,-7),V(24,0,-7) });
                ConfigureZones(layout);
                SeededLayoutSetup.Configure(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save review scene.");
                Debug.Log("PHASE1B_CREATED " + ScenePath);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
        static LargePrototypeLayout.Reservation Reserve(string id, LargePrototypeLayout.ReservationKind kind, Vector3 center, Vector3 size)
            => new LargePrototypeLayout.Reservation { id=id,kind=kind,bounds=new Bounds(center,size) };
        static EnvironmentModule.Socket Socket(string id,Vector3 position,Vector3 outward,float clearance)
            => new EnvironmentModule.Socket { id=id,position=position,outward=outward,clearance=clearance };
        static IEnumerable<Transform> Children(Transform parent) => parent.Cast<Transform>();
        static T[] All<T>() where T:Component => scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<T>(true)).ToArray();
        static GameObject Root(string name) => scene.GetRootGameObjects().Single(g=>g.name==name);
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static Material Material(string name)=>AssetDatabase.LoadAssetAtPath<Material>(Art+"Materials/"+name+".mat") ?? throw new InvalidOperationException(name);
        static Transform Group(string name)
        {
            var g=new GameObject(name); SceneManager.MoveGameObjectToScene(g,scene); return g.transform;
        }
        static GameObject Clone(Transform source)
        {
            var g=Object.Instantiate(source.gameObject); SceneManager.MoveGameObjectToScene(g,scene);
            g.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity); return g;
        }
        static void CopyInto(Transform source,Transform parent,Vector3 local)
        {
            var g=Object.Instantiate(source.gameObject,parent); g.transform.localPosition=local; g.transform.localRotation=Quaternion.identity;
        }
        static void Save(GameObject g,string name,string id,Vector3 pivot,Vector3 size,bool visual,params EnvironmentModule.Socket[] sockets)
        {
            foreach (Transform child in g.transform) child.localPosition-=pivot;
            g.name=name; g.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            if(name=="Warehouse") foreach(var t in g.GetComponentsInChildren<Transform>(true))
                if(t.name=="Aisle Safety Paint" || t.name=="Cargo Staging Paint")
                {
                    var scale=t.localScale;
                    if(scale.x<.15f) scale.x=.15f;
                    if(scale.z<.15f) scale.z=.15f;
                    if(t.name=="Cargo Staging Paint" && scale.x>1)scale.x=1.15f;
                    t.localScale=scale;
                }
            if(name=="ExtractionPresentation") foreach(var t in g.GetComponentsInChildren<Transform>(true))
                if(t.name.StartsWith("Extraction Bay Edge"))
                {
                    var scale=t.localScale;
                    if(scale.x<.16f)scale.x=.16f;
                    if(scale.z<.16f)scale.z=.16f;
                    t.localScale=scale;
                }
            var bounds = new Bounds(Vector3.zero, V(size.x,0,size.z));
            foreach(var renderer in g.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(renderer.bounds);
            foreach(var collider in g.GetComponentsInChildren<BoxCollider>(true))
                for(int corner=0;corner<8;corner++)
                {
                    var sign = new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1);
                    bounds.Encapsulate(collider.transform.TransformPoint(collider.center+Vector3.Scale(sign,collider.size*.5f)));
                }
            var contract = g.AddComponent<EnvironmentModule>();
            contract.Configure(id,bounds,visual,sockets);
            contract.ConfigureClearance(visual ? 0 : .25f, name=="Gate" ? 2.5f : name=="GateWide" ? 3.1f : name=="PipeBridge" ? 3.4f : 0,
                name.StartsWith("Fence"));
            PrefabUtility.SaveAsPrefabAsset(g,PrefabPath+"/"+name+".prefab"); Object.DestroyImmediate(g);
        }
        static GameObject Place(string name,string id,Vector3 position,float yaw=0)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath+"/"+name+".prefab");
            var g=(GameObject)PrefabUtility.InstantiatePrefab(prefab,modules); g.name=id;
            g.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0)); return g;
        }
        static void Box(Transform parent,string name,Vector3 p,Vector3 size,Material material,bool collision=false)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube); g.name=name; g.transform.SetParent(parent,false);
            g.transform.localPosition=p; g.transform.localScale=size; g.GetComponent<Renderer>().sharedMaterial=material;
            if (!collision) Object.DestroyImmediate(g.GetComponent<Collider>());
        }
        static GameObject Fence(bool gate)
        {
            var root=Group(gate?"Gate":"Fence");
            foreach(float x in new[]{-3f,3f}) Box(root,"Steel Post",V(x,1.3f,0),V(.18f,2.6f,.18f),trim,true);
            if(gate)
            {
                // Open leaves alongside the passage; a real five-metre gap remains navigable.
                foreach(float x in new[]{-2.9f,2.9f}) Box(root,"Open Gate Leaf",V(x,1.1f,1.4f),V(.12f,2.2f,2.8f),steel,true);
                Box(root,"Gate Header",V(0,2.7f,0),V(6.2f,.15f,.2f),yellow);
            }
            else
            {
                var box=root.gameObject.AddComponent<BoxCollider>(); box.center=V(0,1.15f,0);box.size=V(6,2.3f,.18f);
                Box(root,"Concrete Curb",V(0,.13f,0),V(6,.26f,.35f),Material("Concrete Walls"));
                foreach(float y in new[]{.35f,2.15f}) Box(root,"Panel Rail",V(0,y,0),V(6,.06f,.06f),trim);
                var wire=new GameObject("Approved Chain Link Mesh",typeof(MeshFilter),typeof(MeshRenderer));wire.transform.SetParent(root,false);
                wire.transform.localPosition=V(-2.9f,.4f,0);wire.transform.localScale=V(5.8f/3.6f,1,1);
                wire.GetComponent<MeshFilter>().sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"Meshes/Chain Link 360x170.asset");
                wire.GetComponent<MeshRenderer>().sharedMaterial=trim;
            }
            return root.gameObject;
        }
        static void AddMarkings()
        {
            var root=Group("Fixed Route Paint - No Collision");root.SetParent(modules,false);
            for(float x=-25;x<23;x+=2) foreach(float z in new[]{-9.2f,-4.8f}) Box(root,"South Freight Lane",V(x,.018f,z),V(1.1f,.012f,.18f),yellow);
            for(float z=-4;z<7;z+=2) foreach(float x in new[]{-2.2f,2.2f}) Box(root,"Warehouse Approach",V(x,.018f,z),V(.18f,.012f,1.1f),yellow);
            foreach(float x in new[]{-28f,-20f}) Box(root,"Deployment Bay",V(x,.018f,-17),V(.18f,.012f,7),yellow);
        }
    }
}
