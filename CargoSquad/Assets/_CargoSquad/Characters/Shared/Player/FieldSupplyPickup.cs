using CargoSquad.Bunker;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
namespace CargoSquad.Player
{
    public sealed class FieldSupplyPickup:MonoBehaviour
    {
        public SupplyKind Kind {get;private set;}public int Amount {get;private set;}public bool Available {get;private set;}
        Material material;Transform symbol;TMP_Text label;
        public void Initialize(SupplyKind kind,int amount)
        {
            Kind=kind;Amount=amount;Available=true;var color=kind==SupplyKind.Healing?new Color(.25f,1,.6f):kind==SupplyKind.Armor?new Color(.4f,.7f,1):new Color(1,.75f,.25f);material=HologramGeometry.Material(color);
            HologramGeometry.Ring("Supply halo",transform,.45f,.04f,material);symbol=new GameObject("Supply symbol").transform;symbol.SetParent(transform,false);symbol.localPosition=Vector3.up;
            if(kind==SupplyKind.Healing){HologramGeometry.Shape("Cross",symbol,PrimitiveType.Cube,Vector3.zero,new Vector3(.18f,.65f,.12f),material);HologramGeometry.Shape("Cross",symbol,PrimitiveType.Cube,Vector3.zero,new Vector3(.65f,.18f,.12f),material);}
            else if(kind==SupplyKind.Armor){HologramGeometry.Shape("Shield",symbol,PrimitiveType.Cube,Vector3.zero,new Vector3(.55f,.6f,.1f),material);HologramGeometry.Shape("Shield point",symbol,PrimitiveType.Cube,Vector3.down*.3f,new Vector3(.32f,.32f,.1f),material).transform.localRotation=Quaternion.Euler(0,0,45);}
            else for(int i=0;i<3;i++)HologramGeometry.Shape("Cartridge",symbol,PrimitiveType.Capsule,new Vector3((i-1)*.22f,0,0),new Vector3(.13f,.3f,.13f),material);
            var obj=new GameObject("Supply label");obj.transform.SetParent(transform,false);obj.transform.localPosition=Vector3.up*1.65f;label=obj.AddComponent<TextMeshPro>();label.font=UI.UiTypography.Font;label.fontSize=1.7f;label.alignment=TextAlignmentOptions.Center;label.color=color;label.rectTransform.sizeDelta=new Vector2(3,.8f);label.text=kind==SupplyKind.Healing?"HEAL +25 / PACK":kind==SupplyKind.Armor?"ARMOR +25 / PACK":"AMMO +24 / WEAPON";
        }
        public bool TryCollect(SurvivorInventory inventory)
        {
            if(!Available || !inventory || !inventory.CollectPickup(Kind,Amount))return false;Available=false;gameObject.SetActive(false);Destroy(gameObject);return true;
        }
        void Update(){if(symbol)symbol.Rotate(Vector3.up,35*Time.deltaTime);if(label && Camera.main)label.transform.rotation=Quaternion.LookRotation(label.transform.position-Camera.main.transform.position);}
        void OnDestroy(){if(material)Destroy(material);}
    }
}
