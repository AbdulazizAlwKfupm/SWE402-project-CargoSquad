#if UNITY_EDITOR
using System.Linq;
using CargoSquad.Maps;
using CargoSquad.Cargo;
using CargoSquad.Missions;
using CargoSquad.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Tests
{
    public sealed class LargePrototypeAssetTests
    {
        const string Folder = "Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs/";
        const string ScenePath = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        static readonly string[] Names = { "Warehouse", "ContainerStorage", "CargoYard", "CoverBarrierCluster", "Fence", "Gate", "Lamp", "PipeService", "ExtractionPresentation", "HelicopterVisual", "SecurityOffice", "StorageShed", "UtilityPowerRoom", "LoadingDock", "PipeBridge", "WaterTank", "ContainerAlley", "ContainerCorner", "FreightTall", "FreightRow", "CoverZigzag", "CoverCorner", "FenceCorner", "FenceEnd", "GateWide", "FloodlightCluster", "MaintenanceArea", "CableSpoolPair", "ExtractionSupport", "Helipad", "DrainTrench" };

        [Test]
        public void ModulesHaveUniqueContractsValidReferencesAndCompatibleCollision()
        {
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach(var name in Names)
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+name+".prefab");
                Assert.That(prefab, Is.Not.Null, name);
                var module=prefab.GetComponent<EnvironmentModule>();
                Assert.That(module, Is.Not.Null, name);
                Assert.That(ids.Add(module.ModuleId), Is.True, "Unique catalogue ID: "+name);
                Assert.That(module.Footprint.size.x, Is.GreaterThan(0));
                Assert.That(module.Footprint.size.z, Is.GreaterThan(0));
                Assert.That(module.AllowedYaw, Is.EqualTo(new[]{0,90,180,270}));
                Assert.That(module.PlacementClearance, Is.GreaterThanOrEqualTo(0));
                Assert.That(module.Sockets.All(c=>c.clearance>=0 && c.outward.sqrMagnitude>.9f), Is.True);
                Assert.That(module.Sockets.Length, Is.GreaterThan(0));
                Assert.That(module.Sockets.Select(s=>s.id).Distinct().Count(), Is.EqualTo(module.Sockets.Length));
                Assert.That(prefab.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
                Assert.That(prefab.GetComponentsInChildren<CargoItem>(true), Is.Empty);
                Assert.That(prefab.GetComponentsInChildren<CargoExtraction>(true), Is.Empty);
                Assert.That(prefab.GetComponentsInChildren<Collider>(true).All(c=>c is BoxCollider && !c.isTrigger), Is.True, name);
                if(module.PresentationOnly) Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty);
                else Assert.That(prefab.GetComponentsInChildren<BoxCollider>(true).Length, Is.GreaterThan(0),name);
                Check(prefab);
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach(var material in renderer.sharedMaterials)
                    {
                        Assert.That(material && material.shader && material.shader.isSupported, Is.True, name+"/"+renderer.name);
                        Assert.That(material.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"));
                    }
            }
        }

        [Test]
        public void FixedSceneKeepsOneGameplayAuthorityAndReservedRoutes()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            try
            {
                var roots=scene.GetRootGameObjects();
                T[] All<T>() where T:Component=>roots.SelectMany(r=>r.GetComponentsInChildren<T>(true)).ToArray();
                Assert.That(All<PlayerController>().Length, Is.EqualTo(1));
                Assert.That(All<CargoItem>().Length, Is.EqualTo(2), "Primary mission package plus optional sealed reserve cache.");
                Assert.That(All<CargoItem>().Count(item => All<CargoExtraction>().Single().IsPrimaryCargo(item)), Is.EqualTo(1));
                Assert.That(All<CargoExtraction>().Length, Is.EqualTo(1));
                Assert.That(All<CargoSquad.UI.CharacterSelection>().Length, Is.EqualTo(1));
                var layout=All<LargePrototypeLayout>().Single();
                Assert.That(layout.PlayableSize, Is.EqualTo(new Vector2(60,48)));
                var ground=roots.Single(r=>r.name=="Ground").GetComponent<BoxCollider>();
                Assert.That(ground.bounds.size.x, Is.EqualTo(60).Within(.01));
                Assert.That(ground.bounds.size.z, Is.EqualTo(48).Within(.01));
                foreach(var kind in new[]{LargePrototypeLayout.ReservationKind.Deployment,LargePrototypeLayout.ReservationKind.Cargo,LargePrototypeLayout.ReservationKind.Extraction,LargePrototypeLayout.ReservationKind.Corridor})
                    Assert.That(layout.Reservations.Any(r=>r.kind==kind), Is.True,kind.ToString());
                foreach(var reservation in layout.Reservations.Where(r=>r.kind==LargePrototypeLayout.ReservationKind.Corridor || r.kind==LargePrototypeLayout.ReservationKind.Deployment))
                {
                    foreach(var box in All<BoxCollider>().Where(b=>b.enabled && !b.isTrigger && !b.attachedRigidbody && b!=ground))
                    {
                        // Only body-height obstacles matter; thin floor paint and overhead gate headers are clear.
                        var envelope=reservation.bounds; envelope.Expand(new Vector3(-.1f,-.2f,-.1f));
                        Assert.That(envelope.Intersects(box.bounds), Is.False,reservation.id+" blocked by "+box.name);
                    }
                }
                Assert.That(layout.Zones.Length, Is.EqualTo(6));
                Assert.That(layout.Zones.Select(z=>z.id).Distinct().Count(), Is.EqualTo(6));
                var modules=All<EnvironmentModule>();
                Assert.That(modules.Select(m=>m.name).Distinct().Count(), Is.EqualTo(modules.Length),"Stable unique placement IDs");
                Assert.That(modules.Select(m=>m.ModuleId).Distinct().Count(), Is.GreaterThanOrEqualTo(22));
                Assert.That(modules.Length, Is.GreaterThan(65));
                foreach(var root in roots) Check(root);
            }
            finally { EditorSceneManager.CloseScene(scene,true); }
        }
        [Test]
        public void ModulePlacementsHaveNoSolidPenetrationsOrUndeclaredFootprintOverlaps()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            try
            {
                Physics.SyncTransforms();
                var modules=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<EnvironmentModule>(true)).ToArray();
                var errors=new System.Collections.Generic.List<string>();
                for(int i=0;i<modules.Length;i++)for(int j=i+1;j<modules.Length;j++)
                {
                    var a=modules[i];var b=modules[j];
                    if(a.BoundaryJoin && b.BoundaryJoin)continue; // Abutting perimeter posts are authored joins.
                    foreach(var ca in a.GetComponentsInChildren<BoxCollider>(true))
                    foreach(var cb in b.GetComponentsInChildren<BoxCollider>(true))
                        if(Physics.ComputePenetration(ca,ca.transform.position,ca.transform.rotation,cb,cb.transform.position,cb.transform.rotation,out _,out float depth) && depth>.025f)
                            errors.Add(a.name+" / "+b.name+" solid penetration "+depth.ToString("F3"));
                    if(a.BoundaryJoin || b.BoundaryJoin || a.PresentationOnly || b.PresentationOnly || a.MinimumHeadroom>0 || b.MinimumHeadroom>0)continue;
                    var aa=WorldFootprint(a);var bb=WorldFootprint(b);
                    float x=Mathf.Min(aa.max.x,bb.max.x)-Mathf.Max(aa.min.x,bb.min.x);
                    float z=Mathf.Min(aa.max.z,bb.max.z)-Mathf.Max(aa.min.z,bb.min.z);
                    if(x>.05f && z>.05f)errors.Add(a.name+" / "+b.name+" footprint overlap "+x.ToString("F2")+" x "+z.ToString("F2"));
                }
                Assert.That(errors, Is.Empty,string.Join("\n",errors.Distinct()));
            }
            finally{EditorSceneManager.CloseScene(scene,true);}
        }
        [Test]
        public void FloorDetailsAreRaisedAndWideEnoughAndLandingMarksDoNotCross()
        {
            foreach(var name in Names)
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+name+".prefab");
                // A hover-anchor origin is at the fuselage, not the ground plane.
                if(prefab.GetComponent<EnvironmentModule>().Sockets.Any(c=>c.id=="hover-anchor"))continue;
                foreach(var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var bounds=r.bounds;
                    if(bounds.min.y<.001f || bounds.max.y>.12f || r.GetComponent<TMPro.TMP_Text>())continue;
                    Assert.That(Mathf.Min(bounds.size.x,bounds.size.z),Is.GreaterThanOrEqualTo(.139f),name+"/"+r.name+" subpixel floor detail");
                }
            }
            var pad=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"Helipad.prefab");
            var cross=pad.GetComponentsInChildren<Transform>().Single(t=>t.name=="Landing H Crossbar");
            Assert.That(cross.localScale.x,Is.EqualTo(1.6f).Within(.001f));
        }
        static Bounds WorldFootprint(EnvironmentModule module)
        {
            var local=module.Footprint;var bounds=new Bounds(module.transform.TransformPoint(local.center),Vector3.zero);
            for(int i=0;i<8;i++)bounds.Encapsulate(module.transform.TransformPoint(local.center+Vector3.Scale(local.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
            return bounds;
        }
        static void Check(GameObject root)
        {
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), Is.Zero,t.name);
                foreach(var component in t.GetComponents<Component>())
                {
                    if(!component) continue;
                    using var data=new SerializedObject(component);
                    var p=data.GetIterator();
                    while(p.Next(true))
                        if(p.propertyType==SerializedPropertyType.ObjectReference && !p.objectReferenceValue)
                            Assert.That(p.objectReferenceInstanceIDValue, Is.Zero,t.name+"."+p.propertyPath);
                }
            }
        }
    }
}
#endif
