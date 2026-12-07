using CargoSquad.Missions;
using CargoSquad.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace CargoSquad.UI
{
    public sealed class FieldMissionHud:MonoBehaviour
    {
        CharacterSelection selection;SecretCargoPuzzle puzzle;CargoExtraction mission;PlayerController player;GameObject canvas,brief;TMP_Text progress,controls;float started=-1;CanvasGroup briefGroup;
        void Start()
        {
            selection=GetComponent<CharacterSelection>();puzzle=FindFirstObjectByType<SecretCargoPuzzle>();mission=FindFirstObjectByType<CargoExtraction>();player=FindFirstObjectByType<PlayerController>();
            canvas=new GameObject("Field Mission Readout",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));canvas.transform.SetParent(transform,false);canvas.layer=5;canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;canvas.GetComponent<Canvas>().sortingOrder=91;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var panel=Rect("Access Code Objective",canvas.transform,new Vector2(350,118),new Vector2(-16,-16));panel.anchorMin=panel.anchorMax=panel.pivot=Vector2.one;panel.gameObject.AddComponent<Image>().color=new Color(.025f,.055f,.07f,.93f);panel.GetComponent<Image>().raycastTarget=false;
            progress=UiTypography.Apply(Rect("Code Progress",panel,new Vector2(326,100),Vector2.zero).gameObject,"",18,new Color(1,.85f,.45f));
            var footer=Rect("Controller legend",canvas.transform,new Vector2(500,45),new Vector2(-16,16));footer.anchorMin=footer.anchorMax=footer.pivot=new Vector2(1,0);controls=UiTypography.Apply(footer.gameObject,"",16,new Color(.65f,.9f,.95f),TextAlignmentOptions.BottomRight);
            var notice=Rect("Deployment Objectives",canvas.transform,new Vector2(400,62),new Vector2(0,-16));notice.anchorMin=notice.anchorMax=new Vector2(.5f,1);notice.pivot=new Vector2(.5f,1);brief=notice.gameObject;brief.AddComponent<Image>().color=new Color(.02f,.05f,.07f,.94f);brief.GetComponent<Image>().raycastTarget=false;briefGroup=brief.AddComponent<CanvasGroup>();briefGroup.blocksRaycasts=false;briefGroup.interactable=false;
            UiTypography.Apply(Rect("Briefing",brief.transform,new Vector2(380,50),Vector2.zero).gameObject,"MISSION / Recover the primary cargo\nOPTIONAL / The Lost Access Code",17,Color.white);
        }
        void Update()
        {
            if(!canvas)return;bool active=selection && selection.HasStarted && !mission.IsComplete;canvas.SetActive(active);if(!active)return;if(started<0)started=Time.unscaledTime;brief.SetActive(Time.unscaledTime-started<4.5f && Time.timeScale>0);briefGroup.alpha=1-Mathf.InverseLerp(3.5f,4.5f,Time.unscaledTime-started);
            if(puzzle)
            {
                string hint=puzzle.NeedsCarrier && !puzzle.Unlocked?"One fragment is on a GOLD-marked code carrier.":"Find the numbered hologram fragments around the map.";
                if(puzzle.CarrierFragmentOnGround)hint="FRAGMENT 4 ON GROUND / Collect its gold code plate.";
                if(puzzle.NeedsCarrier && puzzle.Carrier && !puzzle.Carrier.IsDead)
                {
                    Vector3 delta=puzzle.Carrier.transform.position-player.transform.position;string bearing=(delta.z>3?"N":delta.z< -3?"S":"")+(delta.x>3?"E":delta.x< -3?"W":"");hint+=$"  {bearing} {delta.magnitude:0}m";
                }
                progress.text=puzzle.Unlocked?"SEALED RESERVE / UNLOCKED\nCarry the reserve package to extraction.":$"THE LOST ACCESS CODE  /  {puzzle.Progress}/4\n<size=28>{puzzle.KnownCode}</size>\n<size=15>{hint}</size>";
            }
            controls.text=PlayerInputContext.GamepadInUse?"<sprite name=\"R2\"> Shoot  <sprite name=\"Triangle\"> Reload  <sprite name=\"L1\"> Ability\n<sprite name=\"Square\"> Interact  <sprite name=\"L2\"> Sprint  <sprite name=\"Options\"> Pause":"R: Reload   Q: Ability   E: Interact\n4 / 5 / 6: Supplies   Esc: Settings / controls";
        }
        static RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 pos){var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.gameObject.layer=5;rect.SetParent(parent,false);rect.sizeDelta=size;rect.anchoredPosition=pos;return rect;}
    }
}
