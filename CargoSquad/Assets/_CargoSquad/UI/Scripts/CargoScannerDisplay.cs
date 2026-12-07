using CargoSquad.Cargo;
using CargoSquad.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace CargoSquad.UI
{
    public sealed class CargoScannerDisplay:MonoBehaviour
    {
        private CharacterAbility ability;
        private TMP_Text readout;
        private GameObject canvas;
        void Awake()
        {
            ability=GetComponent<CharacterAbility>();
            canvas=new GameObject("Cargo Scan",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));canvas.transform.SetParent(transform,false);canvas.layer=5;
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;canvas.GetComponent<Canvas>().sortingOrder=85;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);
            var obj=new GameObject("Scan Readout",typeof(RectTransform));obj.layer=5;var rect=obj.GetComponent<RectTransform>();rect.SetParent(canvas.transform,false);rect.anchorMin=rect.anchorMax=new Vector2(1,.5f);rect.pivot=new Vector2(1,.5f);rect.anchoredPosition=new Vector2(-20,0);rect.sizeDelta=new Vector2(300,300);
            readout=UiTypography.Apply(obj,"",18,new Color(1,.85f,.35f),TextAlignmentOptions.TopRight);
        }
        public CargoItem[] Detected
        {
            get
            {
                if(!ability || !ability.ScanActive)return System.Array.Empty<CargoItem>();
                var list=new System.Collections.Generic.List<CargoItem>();
                foreach(var cargo in FindObjectsByType<CargoItem>(FindObjectsSortMode.None))
                    if(!cargo.IsDestroyed && !cargo.IsDelivered && Vector3.Distance(cargo.transform.position,transform.position)<=ability.ScanRadius)list.Add(cargo);
                return list.ToArray();
            }
        }
        void Update()
        {
            canvas.SetActive(ability.ScanActive);if(!ability.ScanActive)return;
            var text="CARGO SCAN\n";
            foreach(var cargo in Detected)text+=$"{cargo.ResourceCategory.ToString().ToUpperInvariant()}  {Vector3.Distance(cargo.transform.position,transform.position):0} m\n";
            readout.text=text;
        }
    }
}
