using System;
using System.IO;
using System.Linq;
using CargoSquad.Maps;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CargoSquad.Editor
{
    public static partial class LargePrototypeSetup
    {
        // Rebuild writes only the review scene and this catalogue. Backups include existing GUID files.
        static void PrepareRebuild(bool rebuild)
        {
            var loaded = SceneManager.GetSceneByPath(ScenePath);
            if (loaded.IsValid() && loaded.isLoaded)
                throw new InvalidOperationException("Close the large prototype before rebuilding. Unsaved/open scenes are never replaced.");
            if(File.Exists(ScenePath+".meta") && !File.Exists(ScenePath))
                throw new InvalidOperationException("Restore the missing prototype scene from backup before rebuilding; its GUID must not be replaced.");
            if(Directory.Exists(PrefabPath))foreach(string meta in Directory.GetFiles(PrefabPath,"*.meta"))
                if(!File.Exists(meta.Substring(0,meta.Length-5)))
                    throw new InvalidOperationException("Restore missing prefab before rebuilding: "+meta);
            if (!rebuild) return;
            string backup = "Library/LargePrototypeBackups/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
            Directory.CreateDirectory(backup);
            foreach (string path in new[] { ScenePath, ScenePath + ".meta", PrefabPath + ".meta" })
                if (File.Exists(path)) File.Copy(path, backup + "/" + Path.GetFileName(path));
            if (Directory.Exists(PrefabPath))
            {
                Directory.CreateDirectory(backup + "/Prefabs");
                foreach (string path in Directory.GetFiles(PrefabPath))
                    File.Copy(path, backup + "/Prefabs/" + Path.GetFileName(path));
            }
            Debug.Log("Large prototype outputs backed up to " + backup + ". Original scenes and settings are outside the write scope.");
        }

        static Transform Assembly(string name) => Group(name);
        static void SaveAssembly(Transform root, string name, string id, Vector3 footprint, bool visual = false,
            float socketWidth = 3, Vector3? socket = null)
        {
            var connections=new[]{Socket("service-approach",socket ?? V(0,0,-footprint.z*.5f-.5f),Vector3.back,socketWidth)};
            if(name=="FenceCorner")connections=new[]{Socket("east-join",V(2.8f,0,0),Vector3.right,0),Socket("south-join",V(0,0,-2.8f),Vector3.back,0)};
            if(name=="FenceEnd")connections=new[]{Socket("fence-termination",Vector3.zero,Vector3.forward,0)};
            if(name=="GateWide" || name=="ContainerAlley")connections=new[]{Socket("south-passage",V(0,0,-footprint.z*.5f-.5f),Vector3.back,socketWidth),Socket("north-passage",V(0,0,footprint.z*.5f+.5f),Vector3.forward,socketWidth)};
            if(name=="PipeBridge")connections=new[]{Socket("south-passage",V(0,0,-1.5f),Vector3.back,6.6f),Socket("north-passage",V(0,0,1.5f),Vector3.forward,6.6f),Socket("pipe-west",V(-4,4.8f,0),Vector3.left,.5f),Socket("pipe-east",V(4,4.8f,0),Vector3.right,.5f)};
            if(name=="LoadingDock")connections=new[]{Socket("truck-front",V(0,0,-2.3f),Vector3.back,4),Socket("dock-transfer",V(0,1.1f,0),Vector3.up,3)};
            if(name=="WaterTank")connections=new[]{Socket("outflow",V(1.55f,.5f,0),Vector3.right,1),Socket("maintenance",V(0,0,-2.3f),Vector3.back,1.5f)};
            if(name=="SecurityOffice")connections=new[]{Socket("door",V(0,0,-3),Vector3.back,3)};
            if(name=="UtilityPowerRoom")connections=new[]{Socket("door",V(-1.3f,0,-3.3f),Vector3.back,3)};
            if(name=="StorageShed")connections=ShedSockets();
            if(name=="ContainerCorner")connections=ContainerCornerSockets(); // Outdoors: never a cargo location.
            Save(root.gameObject,name,"industrial."+id+".v1",Vector3.zero,footprint,visual,connections);
        }
        static void Part(Transform root, string name, Vector3 p, Vector3 size, string material, bool solid = false)
            => Box(root, name, p, size, Material(material), solid);
        static void Floor(Transform root, Vector3 size)
            => Part(root,"Raised Concrete Apron",V(0,.025f,0),V(size.x,.04f,size.z),"Warehouse Floor");
        static void Tube(Transform root, string name, Vector3 from, Vector3 to, float diameter, string material)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cylinder);g.name=name;g.transform.SetParent(root,false);
            g.transform.localPosition=(from+to)*.5f;g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(to-from).normalized);
            g.transform.localScale=V(diameter,Vector3.Distance(from,to)*.5f,diameter);
            g.GetComponent<Renderer>().sharedMaterial=Material(material);Object.DestroyImmediate(g.GetComponent<Collider>());
        }
        static void Drum(Transform root,string name,Vector3 p,Vector3 size,string material,bool solid)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cylinder);g.name=name;g.transform.SetParent(root,false);
            g.transform.localPosition=p;g.transform.localScale=V(size.x,size.y*.5f,size.z);
            g.GetComponent<Renderer>().sharedMaterial=Material(material);Object.DestroyImmediate(g.GetComponent<Collider>());
            if(solid){var box=g.AddComponent<BoxCollider>();box.size=V(1,2,1);}
        }
        static void Label(Transform root,string text,Vector3 p,float width,float size=3.3f,bool floor=false)
        {
            var g=new GameObject("Sign "+text,typeof(TextMeshPro));g.transform.SetParent(root,false);g.transform.localPosition=p;
            if(floor)g.transform.localRotation=Quaternion.Euler(90,0,0);
            var label=g.GetComponent<TextMeshPro>();
            label.font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            label.text=text;label.fontSize=size;label.fontStyle=FontStyles.Bold;label.color=Material("Packing Tape and Paper").GetColor("_BaseColor");
            label.alignment=TextAlignmentOptions.Center;label.textWrappingMode=TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta=new Vector2(width,1);label.ForceMeshUpdate();
        }
        static Transform Reuse(Transform parent,string prefabName,Vector3 p,float yaw=0)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath+"/"+prefabName+".prefab");
            var g=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent);
            PrefabUtility.UnpackPrefabInstance(g,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            foreach(var module in g.GetComponentsInChildren<EnvironmentModule>(true)) Object.DestroyImmediate(module);
            g.transform.localPosition=p;g.transform.localRotation=Quaternion.Euler(0,yaw,0);return g.transform;
        }
        static void WarmLight(Transform root,Vector3 p,float range=6,float intensity=5)
        {
            var g=new GameObject("Warm Utility Light",typeof(Light));g.transform.SetParent(root,false);g.transform.localPosition=p;
            g.transform.localRotation=Quaternion.Euler(65,0,0);
            var light=g.GetComponent<Light>();light.type=LightType.Spot;light.color=new Color(1,.76f,.48f);
            light.intensity=intensity;light.range=range;light.spotAngle=85;light.shadows=LightShadows.None;
            Part(root,"Warm Diffuser",p,V(.6f,.13f,.3f),"Warm Lamp Lens");
        }
        static void Freight(Transform root,Vector3 p,Vector3 size,bool pale=false)
        {
            Part(root,"Freight Pallet",p+V(0,.12f,0),V(size.x+.12f,.24f,size.z+.12f),"Packing Carton",true);
            Part(root,"Wrapped Freight",p+V(0,.24f+size.y*.5f,0),size,pale?"Packing Carton Light":"Packing Carton",true);
            foreach(float x in new[]{-.27f,.27f}) Part(root,"Freight Band",p+V(x,.25f+size.y,0),V(.14f,.025f,size.z+.03f),"Packing Tape and Paper");
            Part(root,"Shipping Placard",p+V(0,.24f+size.y*.6f,-size.z*.5f-.015f),V(size.x*.45f,.32f,.025f),"Packing Tape and Paper");
        }
        static void Mark(Transform root,string name,Vector3 p,Vector3 size)
            => Part(root,name,p,size,"Worn Safety Yellow");

        static void BuildVariety()
        {
            var r=Assembly("SecurityOffice");Floor(r,V(6,0,5));
            Part(r,"Office Body",V(0,1.45f,0),V(5.4f,2.8f,4.4f),"Concrete Walls",true);
            Part(r,"Dark Roof Cap",V(0,2.95f,0),V(5.8f,.22f,4.8f),"Dark Galvanized Steel");
            foreach(float x in new[]{-1.55f,1.55f})
            {
                Part(r,"Window Frame",V(x,1.8f,-2.24f),V(1.55f,1.2f,.12f),"Galvanized Trim");
                Part(r,"Security Glazing",V(x,1.8f,-2.32f),V(1.35f,1,.04f),"Smoked Cockpit Glass");
                Part(r,"Window Mullion",V(x,1.8f,-2.36f),V(.12f,1,.05f),"Galvanized Trim");
            }
            Part(r,"Office Door",V(0,1.1f,-2.25f),V(.9f,2.1f,.14f),"Petrol Blue Container");
            Part(r,"Security Fascia",V(0,2.55f,-2.3f),V(4.7f,.45f,.16f),"Oxide Red Container");
            Label(r,"SECURITY / 01",V(0,2.55f,-2.4f),4.4f,3.1f);WarmLight(r,V(2.5f,2.8f,-2.6f),5,4);
            Tube(r,"Radio Mast",V(1.6f,3,1),V(1.6f,4.3f,1),.14f,"Galvanized Trim");
            SaveAssembly(r,"SecurityOffice","security-office",V(6,0,6),false,3);

            r=Assembly("StorageShed");Floor(r,V(11,0,8));
            foreach(float x in new[]{-5f,5f})
            {
                Part(r,"Shed Side Wall",V(x,1.7f,0),V(.3f,3.4f,7.5f),"Petrol Blue Container",true);
                for(float z=-3.4f;z<3.6f;z+=.6f)Part(r,"Broad Cladding Rib",V(x*.985f,1.8f,z),V(.15f,3.2f,.13f),"Galvanized Trim");
                Part(r,"Roof Edge",V(x,3.6f,0),V(.45f,.22f,8),"Dark Galvanized Steel");
                Part(r,"Front Corner",V(x,1.9f,3.7f),V(.4f,3.8f,.4f),"Dark Galvanized Steel",true);
            }
            Part(r,"Rear Cutaway",V(0,.6f,-3.7f),V(10,1.2f,.3f),"Concrete Walls",true);
            Part(r,"North Header",V(0,3.65f,3.7f),V(10,.4f,.35f),"Galvanized Trim");
            Label(r,"BULK STORAGE / 02",V(0,3.65f,3.48f),8,4);
            Freight(r,V(-3,0,1),V(2,1.8f,2.1f));Freight(r,V(3,0,.3f),V(2,1,2.2f),true);
            Freight(r,V(-1.5f,0,-2),V(2.2f,.8f,1.3f),true);
            WarmLight(r,V(0,3.3f,2.7f),7,7);ShedCargoRoom(r);
            SaveAssembly(r,"StorageShed","storage-shed",V(11,0,8));

            r=Assembly("UtilityPowerRoom");Floor(r,V(6,0,6));
            Part(r,"Power Room",V(0,1.6f,0),V(5.4f,3.2f,5.4f),"Oxide Red Container",true);
            Part(r,"Concrete Plinth",V(0,.2f,0),V(5.6f,.4f,5.6f),"Concrete Walls");
            Part(r,"Power Roof",V(0,3.3f,0),V(5.8f,.18f,5.8f),"Dark Galvanized Steel");
            Part(r,"Utility Door",V(-1.3f,1.1f,-2.78f),V(1.3f,2.2f,.14f),"Galvanized Trim");
            Part(r,"Vent Surround",V(1.2f,1.7f,-2.79f),V(1.4f,1.5f,.15f),"Dark Galvanized Steel");
            for(float y=1.1f;y<2.4f;y+=.22f)Part(r,"Vent Louver",V(1.2f,y,-2.9f),V(1.25f,.13f,.18f),"Galvanized Trim");
            Label(r,"POWER / 03",V(0,2.8f,-2.84f),4,3.7f);WarmLight(r,V(-1.3f,2.5f,-2.9f),5,4);
            SaveAssembly(r,"UtilityPowerRoom","power-room",V(6,0,6));

            r=Assembly("LoadingDock");
            Part(r,"Dock Platform",V(0,.55f,0),V(7.4f,1.1f,2.8f),"Concrete Walls",true);
            foreach(float x in new[]{-2.6f,2.6f})
            {
                Part(r,"Rubber Dock Bumper",V(x,.55f,-1.5f),V(.35f,.8f,.3f),"Rubber and Cable",true);
                Freight(r,V(x,1.1f,.4f),V(1.3f,.9f,1.4f),x>0);
            }
            Mark(r,"Dock Hazard Edge",V(0,1.12f,-1.2f),V(7.1f,.025f,.22f));
            Label(r,"DOCK 02",V(0,.65f,-1.43f),3.2f,3.3f);
            SaveAssembly(r,"LoadingDock","loading-dock",V(8,0,3.4f));

            r=Assembly("PipeBridge");
            foreach(float x in new[]{-3.65f,3.65f})
            {
                Part(r,"Gantry Foot",V(x,.15f,0),V(.8f,.3f,1.8f),"Concrete Walls",true);
                Part(r,"Gantry Upright",V(x,2.2f,0),V(.3f,4.4f,.45f),"Dark Galvanized Steel",true);
                Mark(r,"Gantry Safety Band",V(x,.8f,-.24f),V(.32f,.45f,.07f));
            }
            Part(r,"Overhead Pipe Collision",V(0,4.2f,0),V(7.3f,.9f,1.8f),"Dark Galvanized Steel",true);
            foreach(float z in new[]{-.55f,0,.55f}) Tube(r,"Elevated Service Main",V(-4,4.8f,z),V(4,4.8f,z),.4f,z==0?"Petrol Blue Container":"Galvanized Trim");
            foreach(float x in new[]{-2.8f,0,2.8f})Part(r,"Pipe Saddle",V(x,4.65f,0),V(.22f,.25f,1.8f),"Dark Galvanized Steel");
            SaveAssembly(r,"PipeBridge","pipe-bridge",V(8.3f,0,2.2f),false,6.6f,V(0,0,-1.5f));

            r=Assembly("WaterTank");Floor(r,V(3.6f,0,3.6f));
            foreach(float x in new[]{-1f,1f})foreach(float z in new[]{-1f,1f})Part(r,"Tank Support",V(x,.8f,z),V(.22f,1.6f,.22f),"Dark Galvanized Steel",true);
            Drum(r,"Industrial Water Tank",V(0,3.1f,0),V(3,3.6f,3),"Galvanized Trim",true);
            foreach(float y in new[]{1.45f,3.1f,4.75f})Drum(r,"Tank Steel Band",V(0,y,0),V(3.12f,.14f,3.12f),"Dark Galvanized Steel",false);
            Drum(r,"Tank Cap",V(0,4.95f,0),V(1.3f,.22f,1.3f),"Dark Galvanized Steel",false);
            Tube(r,"Tank Outflow",V(1.55f,.5f,0),V(1.55f,2,0),.22f,"Petrol Blue Container");
            Label(r,"WATER / 04",V(0,3.25f,-1.53f),2.5f,3);
            SaveAssembly(r,"WaterTank","water-tank",V(3.6f,0,3.6f));

            r=Assembly("ContainerAlley");
            Reuse(r,"ContainerStorage",V(-2.8f,0,0));Reuse(r,"ContainerStorage",V(2.8f,0,0),180);
            foreach(float x in new[]{-1.3f,1.3f})Mark(r,"Alley Edge",V(x,.025f,0),V(.16f,.018f,4.4f));
            SaveAssembly(r,"ContainerAlley","container-alley",V(8.5f,0,6),false,3.1f);

            r=Assembly("ContainerCorner");
            Reuse(r,"ContainerStorage",V(-2.8f,0,-.8f));Reuse(r,"ContainerStorage",V(.8f,0,3.3f),90);
            Freight(r,V(.6f,0,-.8f),V(1.5f,1.3f,1.5f),true);
            SaveAssembly(r,"ContainerCorner","container-corner",V(9,0,10));

            r=Assembly("FreightTall");Freight(r,Vector3.zero,V(2,1.3f,2),true);Freight(r,V(0,1.54f,0),V(1.5f,1,1.5f));
            SaveAssembly(r,"FreightTall","freight-tall",V(3,0,3));
            r=Assembly("FreightRow");
            foreach(float z in new[]{-1.7f,1.7f})Freight(r,V(0,0,z),V(1.7f,z<0?.8f:1.5f,1.8f),z<0);
            SaveAssembly(r,"FreightRow","freight-row",V(3,0,6));

            r=Assembly("CoverZigzag");
            foreach(var p in new[]{V(-.6f,0,-1),V(.6f,0,1)})
            {
                Part(r,"Staggered Concrete",p+V(0,.55f,0),V(1.5f,1.1f,.55f),"Concrete Walls",true);
                Mark(r,"Cover Cap",p+V(0,1.12f,0),V(1.5f,.04f,.55f));
            }
            SaveAssembly(r,"CoverZigzag","cover-zigzag",V(3,0,3.4f));
            r=Assembly("CoverCorner");
            Part(r,"Long Cover",V(0,.6f,1),V(3.8f,1.2f,.65f),"Concrete Walls",true);
            Part(r,"Return Cover",V(-1.55f,.6f,-.5f),V(.65f,1.2f,2.5f),"Concrete Walls",true);
            Drum(r,"Cable Reel",V(.7f,.65f,-.6f),V(1.1f,1.3f,1.1f),"Packing Carton",true);
            SaveAssembly(r,"CoverCorner","cover-corner",V(4.5f,0,4));

            r=Assembly("FenceCorner");
            foreach(float yaw in new[]{0f,90f})
            {
                var wing=new GameObject("Corner Wing").transform;wing.SetParent(r,false);wing.localRotation=Quaternion.Euler(0,yaw,0);
                Part(wing,"Corner Fence",V(1.4f,1.1f,0),V(2.8f,2.2f,.16f),"Dark Galvanized Steel",true);
                Part(wing,"Corner Rail",V(1.4f,2.3f,0),V(2.9f,.14f,.2f),"Galvanized Trim");
            }
            Part(r,"Corner Post",V(0,1.3f,0),V(.25f,2.6f,.25f),"Galvanized Trim",true);
            SaveAssembly(r,"FenceCorner","fence-corner",V(0,0,0),false,0);
            r=Assembly("FenceEnd");
            Part(r,"End Bollard",V(0,1.3f,0),V(.3f,2.6f,.3f),"Galvanized Trim",true);
            Part(r,"End Base",V(0,.15f,0),V(.6f,.3f,.6f),"Concrete Walls",true);
            Mark(r,"End Reflector",V(0,1.1f,-.17f),V(.32f,.4f,.04f));
            SaveAssembly(r,"FenceEnd","fence-end",V(.6f,0,.6f),false,0);

            r=Assembly("GateWide");
            foreach(float x in new[]{-3.3f,3.3f})
            {
                Part(r,"Checkpoint Post",V(x,1.7f,0),V(.3f,3.4f,.4f),"Dark Galvanized Steel",true);
                Mark(r,"Checkpoint Reflector",V(x,1,-.23f),V(.32f,.5f,.05f));
            }
            Part(r,"Checkpoint Header",V(0,3.5f,0),V(7,.3f,.65f),"Petrol Blue Container");
            Label(r,"CARGO SQUAD / DEPLOY",V(0,3.5f,-.36f),6,3.5f);
            SaveAssembly(r,"GateWide","gate-wide",V(7,0,1),false,6.2f,V(0,0,-1));

            r=Assembly("FloodlightCluster");Reuse(r,"Lamp",V(-.85f,0,0));Reuse(r,"Lamp",V(.85f,0,0),180);
            SaveAssembly(r,"FloodlightCluster","floodlight-cluster",V(3,0,2));
            r=Assembly("MaintenanceArea");Floor(r,V(7,0,6));
            foreach(float x in new[]{-1.8f,1.8f})
            {
                Part(r,"Machinery Base",V(x,.25f,0),V(2.1f,.5f,3.6f),"Concrete Walls",true);
                Part(r,"Generator Housing",V(x,1.2f,0),V(1.8f,1.4f,3),"Helicopter Olive",true);
                for(float z=-1;z<=1;z+=.4f)Part(r,"Generator Vent",V(x,1.5f,z),V(1.7f,.15f,.15f),"Dark Galvanized Steel");
                Tube(r,"Exhaust",V(x,1.8f,1),V(x,3,1),.22f,"Galvanized Trim");
            }
            Part(r,"Maintenance Control",V(0,1.1f,2),V(1,2.2f,.6f),"Galvanized Trim",true);
            Part(r,"Service Sign Backing",V(0,2.6f,2.25f),V(3.9f,.6f,.15f),"Dark Galvanized Steel");
            Label(r,"SERVICE / 05",V(0,2.6f,2.15f),3.5f,3.3f);
            SaveAssembly(r,"MaintenanceArea","maintenance-area",V(7,0,6));
            r=Assembly("CableSpoolPair");
            foreach(float z in new[]{-1f,1f})
            {
                Drum(r,"Cable Spool",V(0,.65f,z),V(1.8f,1.3f,1.8f),"Packing Carton",true);
                foreach(float y in new[]{.15f,1.2f})Drum(r,"Spool Flange",V(0,y,z),V(2,.15f,2),"Packing Carton Light",false);
                Drum(r,"Coiled Cable",V(0,.65f,z),V(1.9f,.6f,1.9f),"Rubber and Cable",false);
            }
            SaveAssembly(r,"CableSpoolPair","cable-spools",V(3,0,4.2f));

            r=Assembly("ExtractionSupport");Floor(r,V(8,0,6));
            Part(r,"Landing Support Cabinet",V(2.5f,1.1f,1.2f),V(2,2.2f,2),"Petrol Blue Container",true);
            Freight(r,V(-2.2f,0,.8f),V(2,1,2),true);
            foreach(float x in new[]{-1f,1f})Drum(r,"Fuel Drum",V(x,.65f,-1.5f),V(.9f,1.3f,.9f),"Helicopter Olive",true);
            Part(r,"Air Operations Sign Backing",V(0,2.65f,2.1f),V(6.5f,.6f,.15f),"Dark Galvanized Steel");
            Label(r,"AIR OPERATIONS / 06",V(0,2.65f,2),6,3.7f);
            WarmLight(r,V(2.5f,2.5f,0),5,4);
            SaveAssembly(r,"ExtractionSupport","extraction-support",V(8,0,6));

            r=Assembly("Helipad");Floor(r,V(8,0,8));
            foreach(float x in new[]{-1f,1f})Mark(r,"Landing H Upright",V(x,.065f,0),V(.4f,.025f,3));
            Mark(r,"Landing H Crossbar",V(0,.065f,0),V(1.6f,.025f,.4f));
            foreach(float x in new[]{-3.5f,3.5f})Mark(r,"Landing Pad Edge",V(x,.065f,0),V(.22f,.025f,6));
            SaveAssembly(r,"Helipad","helipad",V(8,0,8),true,6);

            r=Assembly("DrainTrench");
            Part(r,"Drain Bed",V(0,.018f,0),V(6,.025f,.5f),"Dark Galvanized Steel");
            for(float x=-2.8f;x<=2.8f;x+=.32f)Part(r,"Broad Drain Grate",V(x,.045f,0),V(.16f,.025f,.42f),"Galvanized Trim");
            SaveAssembly(r,"DrainTrench","drain-trench",V(6,0,.6f),true,0);
        }

        static void PlaceVariety()
        {
            Place("Warehouse","warehouse-01",V(0,0,12));
            var secondary=Place("Warehouse","warehouse-02",V(-18,0,14));
            foreach(var label in secondary.GetComponentsInChildren<TMP_Text>(true))
            {
                if(label.text.Contains("WAREHOUSE"))label.text="STORAGE / 02";
                else if(label.text=="01")label.text="02";
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            }
            Place("SecurityOffice","security-office",V(-15.5f,0,-18));
            Place("GateWide","deployment-checkpoint",V(-24,0,-11));
            Place("FenceEnd","security-fence-end",V(-19.2f,0,-18));
            Place("FenceCorner","security-fence-corner",V(-11.5f,0,-22),270);
            Place("StorageShed","bulk-storage-shed",V(9,0,-17));
            Place("MaintenanceArea","south-machinery",V(-4.5f,0,-17));
            Place("LoadingDock","storage-loading-dock",V(-26.5f,0,14),90);
            Place("ContainerCorner","west-container-corner",V(-17,0,0));
            Place("ContainerAlley","main-yard-alley",V(15,0,0));
            Place("ContainerAlley","enemy-container-alley",V(23,0,15));
            Place("FreightRow","west-freight-row",V(-26.5f,0,-2));
            Place("FreightTall","east-freight-tower",V(4,0,-2.5f));
            Place("CoverZigzag","west-route-cover",V(-4,0,-3));
            Place("CableSpoolPair","service-cable-spools",V(4,0,3.2f));
            Place("UtilityPowerRoom","power-room",V(14.5f,0,14.8f));
            Place("WaterTank","water-tower",V(16,0,21));
            Place("PipeBridge","utility-pipe-bridge",V(14,0,7.8f));
            Place("FloodlightCluster","yard-floodlights",V(18,0,4.8f));
            Place("CoverCorner","west-encounter-cover",V(-26.3f,0,5));
            Place("FreightTall","north-storage-freight",V(-26.5f,0,21.3f));
            Place("ExtractionSupport","air-operations-support",V(23,0,-18));
            Place("ExtractionPresentation","extraction-presentation",V(24,0,-7));
            Place("Helipad","helicopter-landing-pad",V(24,0,1));
            Place("HelicopterVisual","extraction-helicopter",V(24,5.8f,1));
            Place("DrainTrench","yard-drain-west",V(-14,0,-10.3f));
            Place("DrainTrench","yard-drain-centre",V(1,0,-10.3f));
            Place("DrainTrench","warehouse-rear-drain",V(0,0,18));
            foreach(var p in new[]{V(-28.5f,0,-16),V(-8.5f,0,-13),V(1.6f,0,-18),V(28,0,-10),V(-11,0,6),V(10,0,5),V(20,0,21)})
                Place("Lamp","lamp-"+p.x+"-"+p.z,p);
        }
        static void ConfigureZones(LargePrototypeLayout layout)
        {
            LargePrototypeLayout.Zone Zone(string id,string label,Vector3 focus)=>new LargePrototypeLayout.Zone{id=id,label=label,reviewFocus=focus};
            layout.ConfigureZones(new[]{
                Zone("deployment-security","Deployment / Security",V(-18.5f,0,-14)),
                Zone("main-cargo-yard","Main Cargo Yard",V(-1,0,-1)),
                Zone("warehouse-storage","Warehouse / Storage",V(-10.5f,0,12)),
                Zone("utility-service","Utility / Service",V(15,0,15)),
                Zone("enemy-encounter","Container Encounter",V(21,0,14)),
                Zone("helicopter-extraction","Helicopter / Extraction",V(18,0,-4))});
        }
    }
}
