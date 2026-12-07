using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Missions;
using CargoSquad.UI;
using UnityEngine;
namespace CargoSquad.Player
{
    [DisallowMultipleComponent]
    public sealed class FieldSupplySpawner:MonoBehaviour
    {
        [SerializeField]BoxCollider ground;[SerializeField]PlayerController player;[SerializeField]CharacterSelection selection;[SerializeField]CargoExtraction mission;
        [SerializeField,Range(1,3)]int maximumPerKind=2;[SerializeField,Min(2)]float respawnSeconds=25;
        FieldSupplyPickup[] slots;float[] next;bool finished;
        public FieldSupplyPickup[] Pickups=>slots??System.Array.Empty<FieldSupplyPickup>();
        void Start(){slots=new FieldSupplyPickup[maximumPerKind*3];next=new float[slots.Length];}
        void Update()
        {
            if(finished)return;if(mission && mission.IsComplete){finished=true;foreach(var item in Pickups)if(item)Destroy(item.gameObject);return;}
            if(!selection.HasStarted || Time.timeScale<=0 || player.GetComponent<Health>().IsDead)return;
            Vector3 playerPosition=player.GetComponent<Rigidbody>().position;
            for(int i=0;i<slots.Length;i++)
            {
                var item=slots[i];if(item){if(Vector2.Distance(new Vector2(item.transform.position.x,item.transform.position.z),new Vector2(playerPosition.x,playerPosition.z))<1.1f && Mathf.Abs(item.transform.position.y-playerPosition.y)<2 && item.TryCollect(player.GetComponent<SurvivorInventory>()))next[i]=Time.time+respawnSeconds;continue;}
                if(Time.time<next[i])continue;if(!FieldPlacement.TryFind(ground,playerPosition,out var point)){next[i]=Time.time+1;continue;}
                bool crowded=false;foreach(var other in slots)if(other && Vector3.Distance(other.transform.position,point)<2.5f)crowded=true;if(crowded){next[i]=Time.time+.5f;continue;}
                var obj=new GameObject("Field "+(SupplyKind)(i/maximumPerKind));obj.transform.SetParent(transform);obj.transform.position=point;slots[i]=obj.AddComponent<FieldSupplyPickup>();var kind=(SupplyKind)(i/maximumPerKind);slots[i].Initialize(kind,kind==SupplyKind.Healing?1:kind==SupplyKind.Armor?25:24);
            }
        }
    }
}
