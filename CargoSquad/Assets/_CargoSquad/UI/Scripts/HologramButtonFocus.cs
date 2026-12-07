using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace CargoSquad.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class HologramButtonFocus:MonoBehaviour,ISelectHandler,IDeselectHandler,IPointerEnterHandler,IPointerExitHandler
    {
        Outline border;
        bool selected,hovered;
        void Awake()
        {
            border=GetComponent<Outline>();if(!border)border=gameObject.AddComponent<Outline>();border.effectColor=new Color(.3f,1f,.85f);border.effectDistance=new Vector2(2,-2);border.enabled=false;
        }
        void Refresh(){if(border)border.enabled=selected || hovered;}
        public void OnSelect(BaseEventData data){selected=true;Refresh();}
        public void OnDeselect(BaseEventData data){selected=false;Refresh();}
        public void OnPointerEnter(PointerEventData data){hovered=true;Refresh();}
        public void OnPointerExit(PointerEventData data){hovered=false;Refresh();}
        void OnDisable(){selected=hovered=false;Refresh();}
    }
}
