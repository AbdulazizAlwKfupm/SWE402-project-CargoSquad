using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
namespace CargoSquad.Missions
{
    public sealed class CodeFragmentPickup:MonoBehaviour
    {
        SecretCargoPuzzle puzzle;int slot;Material material;TMP_Text label;Transform token;
        public int Slot=>slot;public bool Collected {get;private set;}
        public void Initialize(SecretCargoPuzzle owner,int index,int digit)
        {
            puzzle=owner;slot=index;material=HologramGeometry.Material(new Color(1,.75f,.15f));HologramGeometry.Ring("Fragment halo",transform,.45f,.05f,material);
            token=HologramGeometry.Shape("Code plate",transform,PrimitiveType.Cube,Vector3.up*.9f,new Vector3(.55f,.65f,.08f),material);
            var text=new GameObject("Code fragment label");text.transform.SetParent(transform,false);text.transform.localPosition=Vector3.up*1.7f;label=text.AddComponent<TextMeshPro>();label.font=UiTypography.Font;label.fontSize=2;label.alignment=TextAlignmentOptions.Center;label.rectTransform.sizeDelta=new Vector2(3,1);label.color=new Color(1,.85f,.35f);label.text=$"FRAGMENT {index+1} / {digit}";
        }
        public bool TryCollect()
        {
            if(Collected || !puzzle.CollectFragment(slot))return false;Collected=true;gameObject.SetActive(false);Destroy(gameObject);return true;
        }
        void Update()
        {
            if(token)token.Rotate(Vector3.up,30*Time.deltaTime);if(label && Camera.main)label.transform.rotation=Quaternion.LookRotation(label.transform.position-Camera.main.transform.position);
            if(!puzzle || !puzzle.GameplayActive)return;Vector3 delta=puzzle.PlayerPosition-transform.position;
            if(Mathf.Abs(delta.y)<2 && new Vector2(delta.x,delta.z).magnitude<1.1f)TryCollect();
        }
        void OnDestroy(){if(material)Destroy(material);}
    }
}
