using UnityEngine;
using UnityEngine.AI;
namespace CargoSquad
{
    public static class FieldPlacement
    {
        public static bool TryFind(BoxCollider ground,Vector3 player,out Vector3 result,float minimumDistance=3)
        {
            result=default;if(!ground || !NavMesh.SamplePosition(player,out var start,4,NavMesh.AllAreas))return false;var bounds=ground.bounds;var path=new NavMeshPath();var rooms=Object.FindObjectsByType<CargoSquad.Missions.ReservePackageRoom>(FindObjectsSortMode.None);
            for(int attempt=0;attempt<150;attempt++)
            {
                var point=new Vector3(Random.Range(bounds.min.x+1.4f,bounds.max.x-1.4f),bounds.max.y,Random.Range(bounds.min.z+1.4f,bounds.max.z-1.4f));
                if(Vector3.Distance(point,player)<minimumDistance || !NavMesh.SamplePosition(point,out var hit,.8f,NavMesh.AllAreas) || Mathf.Abs(hit.position.y-bounds.max.y)>.25f)continue;
                bool blocked=false;foreach(var room in rooms)if(room.ContainsInteriorPoint(hit.position))blocked=true;foreach(var collider in Physics.OverlapCapsule(hit.position+Vector3.up*.6f,hit.position+Vector3.up*1.2f,.45f,~0,QueryTriggerInteraction.Ignore))if(collider!=ground){blocked=true;break;}
                if(blocked || !NavMesh.CalculatePath(start.position,hit.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete)continue;result=hit.position;return true;
            }
            return false;
        }
    }
}
