using CargoSquad.Combat;
using CargoSquad.UI;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
namespace CargoSquad.Missions
{
    public sealed class CodeCarrierMarker:MonoBehaviour
    {
        Health health;SecretCargoPuzzle puzzle;TMP_Text label;Material material;bool released;
        public void Initialize(SecretCargoPuzzle owner)
        {
            puzzle=owner;health=GetComponent<Health>();health.Died+=Drop;material=HologramGeometry.Material(new Color(1,.7f,.1f));HologramGeometry.Ring("Code carrier marker",transform,1.1f,.12f,material,.055f);
            var obj=new GameObject("Code carrier beacon");obj.transform.SetParent(transform,false);obj.transform.localPosition=Vector3.up*3;label=obj.AddComponent<TextMeshPro>();label.font=UiTypography.Font;label.fontSize=2;label.color=new Color(1,.8f,.2f);label.alignment=TextAlignmentOptions.Center;label.rectTransform.sizeDelta=new Vector2(5,1.2f);label.text="CODE CARRIER\nFRAGMENT 4";
        }
        void Drop(){if(released)return;released=true;if(label)label.gameObject.SetActive(false);if(puzzle)puzzle.DropCarrierFragment(transform.position);}
        void LateUpdate(){if(label && Camera.main)label.transform.rotation=Quaternion.LookRotation(label.transform.position-Camera.main.transform.position);}
        void OnDestroy(){if(health)health.Died-=Drop;if(material)Destroy(material);}
    }
}
