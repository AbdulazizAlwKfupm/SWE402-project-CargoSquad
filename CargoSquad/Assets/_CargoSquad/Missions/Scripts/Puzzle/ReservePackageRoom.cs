using System.Collections.Generic;
using System.Linq;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.UI;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
namespace CargoSquad.Missions
{
    /// <summary>A real walled reserve room. Its only walk-in opening is a collision-blocking code door.</summary>
    public sealed class ReservePackageRoom:MonoBehaviour
    {
        Transform door;BoxCollider doorCollider;NavMeshObstacle doorObstacle;float openedAt=-1;Vector3 doorRest;
        public bool IsOpen=>openedAt>=0;public Collider DoorCollider=>doorCollider;
        public Vector3 Approach=>transform.TransformPoint(new Vector3(0,0,1.7f));
        public Vector3 PackagePosition=>transform.TransformPoint(new Vector3(0,.25f,-1.8f));
        public bool ContainsInteriorPoint(Vector3 point){point=transform.InverseTransformPoint(point);return Mathf.Abs(point.x)<2.15f && point.z<.3f && point.z> -3.45f;}
        public bool Build(SeededMapGenerator generator,BoxCollider ground,Vector3 player,Material walls,Material signal)
        {
            var module=generator.Bindings.First(b=>b.placementId=="power-room").module.transform;
            var offsets=new[]{new Vector3(0,0,8),new Vector3(0,0,-8),new Vector3(8,0,0),new Vector3(-8,0,0)};
            var random=new System.Random(generator.Plan.Seed^0x27A3);bool placed=false;var bounds=ground.bounds;var path=new NavMeshPath();NavMesh.SamplePosition(player,out var origin,3,NavMesh.AllAreas);
            // Protect every required objective connector, not only the painted floor routes.
            // A closed, carved room must never enclose a required navigation point after Start's readiness check.
            var protectedRoutes=new List<Vector3[]>();
            if(generator.FloorRoutes){protectedRoutes.Add(generator.FloorRoutes.Main);protectedRoutes.AddRange(generator.FloorRoutes.Branches);}
            foreach(var point in generator.Planner.RequiredPoints(generator.Plan).Concat(new[]{generator.ExtractionGroup.position}))
                if(NavMesh.SamplePosition(point,out var goal,.65f,NavMesh.AllAreas) && NavMesh.CalculatePath(origin.position,goal.position,NavMesh.AllAreas,path) && path.status==NavMeshPathStatus.PathComplete)
                    protectedRoutes.Add(path.corners);
            for(int pass=0;pass<2 && !placed;pass++)for(int attempt=0;attempt<260 && !placed;attempt++)
            {
                Vector3 candidate=attempt<offsets.Length?module.TransformPoint(offsets[attempt]):new Vector3(Mathf.Lerp(bounds.min.x+4,bounds.max.x-4,(float)random.NextDouble()),bounds.max.y,Mathf.Lerp(bounds.min.z+4,bounds.max.z-4,(float)random.NextDouble()));candidate.y=bounds.max.y;
                var rotation=Quaternion.Euler(0,module.eulerAngles.y,0);var centre=candidate+rotation*new Vector3(0,1.3f,-1.6f);
                if(Vector3.Distance(candidate,player)<7 || Vector3.Distance(candidate,generator.Plan.CargoPosition)<6 || Vector3.Distance(candidate,generator.ExtractionGroup.position)<7)continue;
                bool blocked=false;foreach(var hit in Physics.OverlapBox(centre,new Vector3(2.3f,1.2f,1.95f),rotation,~0,QueryTriggerInteraction.Ignore))if(hit!=ground){blocked=true;break;}
                if(blocked || !bounds.Contains(new Vector3(centre.x+2.5f,bounds.center.y,centre.z+2.5f)) || !bounds.Contains(new Vector3(centre.x-2.5f,bounds.center.y,centre.z-2.5f)))continue;
                foreach(var route in protectedRoutes)for(int i=1;i<route.Length;i++)if(DistanceToSegment(centre,route[i-1],route[i])<3.5f)blocked=true;
                if(blocked)continue;
                Vector3 front=candidate+rotation*Vector3.forward*1.7f;Vector3 inside=candidate-rotation*Vector3.forward*1.8f;
                if(!NavMesh.SamplePosition(front,out var nav,1,NavMesh.AllAreas) || !NavMesh.SamplePosition(inside,out _,.6f,NavMesh.AllAreas) || !NavMesh.CalculatePath(origin.position,nav.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete)continue;
                transform.SetPositionAndRotation(candidate,rotation);placed=true;
            }
            if(!placed)return false;
            Wall("Reserve west wall",new Vector3(-2,1.3f,-1.6f),new Vector3(.18f,2.6f,3.4f),walls);
            Wall("Reserve east wall",new Vector3(2,1.3f,-1.6f),new Vector3(.18f,2.6f,3.4f),walls);
            Wall("Reserve rear wall",new Vector3(0,1.3f,-3.2f),new Vector3(4.2f,2.6f,.18f),walls);
            Wall("Entry left frame",new Vector3(-1.6f,1.3f,0),new Vector3(.8f,2.6f,.22f),walls);
            Wall("Entry right frame",new Vector3(1.6f,1.3f,0),new Vector3(.8f,2.6f,.22f),walls);
            Wall("Entry lintel",new Vector3(0,2.5f,0),new Vector3(2.4f,.2f,.22f),walls);
            door=Wall("PASSWORD LOCKED DOOR",new Vector3(0,1.2f,0),new Vector3(2.35f,2.4f,.18f),signal);doorRest=door.localPosition;doorCollider=door.GetComponent<BoxCollider>();doorObstacle=door.GetComponent<NavMeshObstacle>();
            var keypad=HologramGeometry.Shape("Door password keypad",transform,PrimitiveType.Cube,new Vector3(1.65f,1.25f,.22f),new Vector3(.4f,.6f,.16f),walls);
            for(int i=0;i<9;i++)HologramGeometry.Shape("Keypad key",transform,PrimitiveType.Cube,new Vector3(1.55f+(i%3)*.1f,1.4f-(i/3)*.12f,.32f),new Vector3(.06f,.07f,.025f),signal);
            var label=new GameObject("Door keypad label");label.transform.SetParent(transform,false);label.transform.localPosition=new Vector3(1.65f,1.8f,.35f);label.transform.localRotation=Quaternion.Euler(0,180,0);var text=label.AddComponent<TextMeshPro>();text.font=UiTypography.Font;text.text="PASSWORD";text.fontSize=.7f;text.color=new Color(1,.8f,.4f);text.alignment=TextAlignmentOptions.Center;text.rectTransform.sizeDelta=new Vector2(1.3f,.3f);
            return true;
        }
        Transform Wall(string name,Vector3 position,Vector3 size,Material material)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name=name;var wall=obj.transform;wall.SetParent(transform,false);wall.localPosition=position;wall.localScale=size;obj.GetComponent<Renderer>().sharedMaterial=material;wall.gameObject.AddComponent<FadeableWall>();var obstacle=wall.gameObject.AddComponent<NavMeshObstacle>();obstacle.shape=NavMeshObstacleShape.Box;obstacle.size=Vector3.one;obstacle.carving=true;return wall;
        }
        static float DistanceToSegment(Vector3 point,Vector3 a,Vector3 b){point.y=a.y=b.y=0;var d=b-a;return Vector3.Distance(point,a+d*(d.sqrMagnitude>.001f?Mathf.Clamp01(Vector3.Dot(point-a,d)/d.sqrMagnitude):0));}
        public void Open(){if(IsOpen)return;doorCollider.enabled=false;doorObstacle.enabled=false;openedAt=Time.unscaledTime;}
        void Update(){if(IsOpen && door)door.localPosition=doorRest+Vector3.left*(2.6f*Mathf.SmoothStep(0,1,(Time.unscaledTime-openedAt)/.6f));}
    }
}
