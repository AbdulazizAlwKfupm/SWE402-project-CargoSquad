using CargoSquad.Bunker;
using CargoSquad.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace CargoSquad.UI
{
    [DisallowMultipleComponent,DefaultExecutionOrder(-150)]
    public sealed class GameplayPauseMenu:MonoBehaviour
    {
        GameObject panel,mainPage,settingsPage,controlsPage;Button resume,settingsBack,controlsBack;Slider volume;TMP_Text volumeText;bool cursorVisible;CursorLockMode cursorLock;float previousScale;
        public bool Visible=>panel && panel.activeSelf;public string Page {get;private set;}="Main";public Slider VolumeSlider=>volume;
        void Awake()=>GameAudioPreferences.ApplySaved();
        void Update()
        {
            var key=Keyboard.current;var pad=Gamepad.current;bool options=pad!=null && pad.startButton.wasPressedThisFrame;bool back=(key!=null && key.escapeKey.wasPressedThisFrame) || (pad!=null && pad.buttonEast.wasPressedThisFrame);
            if(Visible){if(options)Resume();else if(back){if(Page=="Main")Resume();else ShowMain();}return;}
            if(options || (key!=null && key.escapeKey.wasPressedThisFrame))Open();
        }
        public void Open()
        {
            var selection=GetComponent<CharacterSelection>();if(Visible || !selection)return;
            if(selection.HasStarted){var player=FindFirstObjectByType<PlayerController>();if(Time.timeScale<=0 || !player || player.GetComponent<CargoSquad.Combat.Health>().IsDead)return;}
            else if((selection.BasePreview && selection.BasePreview.IsDeploying) || (GetComponent<BunkerSession>() && GetComponent<BunkerSession>().MenuOpen))return;
            if(!panel)Build();previousScale=Time.timeScale;Time.timeScale=0;cursorVisible=Cursor.visible;cursorLock=Cursor.lockState;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            if(!selection.HasStarted && selection.BasePreview)selection.BasePreview.SetInputEnabled(false);panel.SetActive(true);ShowMain();
        }
        public void Resume()
        {
            if(!Visible)return;GameAudioPreferences.Save();panel.SetActive(false);Time.timeScale=previousScale;
            var selection=GetComponent<CharacterSelection>();if(selection && !selection.HasStarted && selection.BasePreview)selection.BasePreview.SetInputEnabled(true);
            Cursor.lockState=cursorLock;Cursor.visible=cursorVisible;EventSystem.current?.SetSelectedGameObject(null);
        }
        public void ReturnToBunker(){var bunker=GetComponent<BunkerSession>();bunker?.BankCarriedSupplies();bunker?.SaveCurrent();Resume();SceneManager.LoadScene(gameObject.scene.path);}
        public void ShowMain(){Page="Main";mainPage.SetActive(true);settingsPage.SetActive(false);controlsPage.SetActive(false);GameAudioPreferences.Save();EventSystem.current?.SetSelectedGameObject(resume.gameObject);}
        public void ShowSettings(){Page="Settings";mainPage.SetActive(false);settingsPage.SetActive(true);controlsPage.SetActive(false);volume.SetValueWithoutNotify(GameAudioPreferences.Volume);RefreshVolume();EventSystem.current?.SetSelectedGameObject(volume.gameObject);}
        public void ShowControls(){Page="Controls";mainPage.SetActive(false);settingsPage.SetActive(false);controlsPage.SetActive(true);EventSystem.current?.SetSelectedGameObject(controlsBack.gameObject);}
        void RefreshVolume(){volumeText.text=$"MASTER VOLUME  {GameAudioPreferences.Volume*100:0}%";}
        void OnDestroy(){if(Visible)Resume();}
        static RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 pos){var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.gameObject.layer=5;rect.SetParent(parent,false);rect.sizeDelta=size;rect.anchoredPosition=pos;return rect;}
        TMP_Text Text(Transform parent,string title,Vector2 size,Vector2 pos,int font=20)=>UiTypography.Apply(Rect(title,parent,size,pos).gameObject,title,font,Color.white);
        void Build()
        {
            panel=new GameObject("Pause Menu",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));panel.transform.SetParent(transform,false);panel.layer=5;var canvas=panel.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=170;
            var scaler=panel.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var shade=Rect("Shade",panel.transform,Vector2.zero,Vector2.zero);shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.gameObject.AddComponent<Image>().color=new Color(.015f,.03f,.045f,.97f);
            mainPage=Rect("Main",panel.transform,new Vector2(800,650),Vector2.zero).gameObject;settingsPage=Rect("Settings",panel.transform,new Vector2(800,650),Vector2.zero).gameObject;controlsPage=Rect("Controls",panel.transform,new Vector2(900,680),Vector2.zero).gameObject;
            Text(mainPage.transform,"PAUSED",new Vector2(700,65),new Vector2(0,220),36);Text(mainPage.transform,"Unused supplies are banked on an alive return. Unextracted cargo stays behind.",new Vector2(800,55),new Vector2(0,155),17);
            resume=Button("RESUME",mainPage.transform,75,Resume);Button("SETTINGS",mainPage.transform,0,ShowSettings);Button("CONTROLS",mainPage.transform,-75,ShowControls);Button("RETURN TO BUNKER",mainPage.transform,-150,ReturnToBunker);
            Text(settingsPage.transform,"SETTINGS",new Vector2(700,65),new Vector2(0,200),36);volumeText=Text(settingsPage.transform,"MASTER VOLUME",new Vector2(650,45),new Vector2(0,105),24);
            var track=Rect("Master Volume",settingsPage.transform,new Vector2(520,34),new Vector2(0,30));track.gameObject.AddComponent<Image>().color=new Color(.07f,.15f,.19f);volume=track.gameObject.AddComponent<Slider>();volume.minValue=0;volume.maxValue=1;
            var fillArea=Rect("Fill Area",track,new Vector2(490,16),Vector2.zero);var fill=Rect("Fill",fillArea,Vector2.zero,Vector2.zero);fill.anchorMin=Vector2.zero;fill.anchorMax=Vector2.one;fill.sizeDelta=Vector2.zero;fill.gameObject.AddComponent<Image>().color=new Color(.25f,.85f,.75f);volume.fillRect=fill;
            var handleArea=Rect("Handle Area",track,new Vector2(490,34),Vector2.zero);var handle=Rect("Handle",handleArea,new Vector2(22,40),Vector2.zero);var handleImage=handle.gameObject.AddComponent<Image>();handleImage.color=Color.white;volume.handleRect=handle;volume.targetGraphic=handleImage;volume.onValueChanged.AddListener(value=>{GameAudioPreferences.SetVolume(value);RefreshVolume();});
            Text(settingsPage.transform,"Drag the slider or use left/right on the controller.\nVolume is saved for the next session.",new Vector2(700,70),new Vector2(0,-55),18);settingsBack=Button("BACK",settingsPage.transform,-160,ShowMain);
            Text(controlsPage.transform,"CONTROLS",new Vector2(800,60),new Vector2(0,260),34);
            Text(controlsPage.transform,"KEYBOARD / MOUSE",new Vector2(340,40),new Vector2(-205,190),23);Text(controlsPage.transform,"PLAYSTATION",new Vector2(340,40),new Vector2(205,190),23);
            string left="WASD  Move\nMouse  Look / aim\nLeft mouse  Shoot\nR  Reload\nQ  Character ability\nE  Cargo / interact\nShift  Sprint\n4 / 5 / 6  Heal / armor / ammo\nEsc  Pause / back";
            string right="Left stick  Move\nRight stick  Look / aim\n<sprite name=\"R2\"> Shoot\n<sprite name=\"Triangle\"> Reload\n<sprite name=\"L1\"> Character ability\n<sprite name=\"Square\"> Cargo / interact\n<sprite name=\"L2\"> Sprint\nDpad Up / Right / Down  Supplies\n<sprite name=\"Options\"> Pause   <sprite name=\"Cross\"> Confirm   <sprite name=\"Circle\"> Back";
            var l=Text(controlsPage.transform,left,new Vector2(390,380),new Vector2(-205,-20),20);l.alignment=TextAlignmentOptions.TopLeft;l.lineSpacing=8;
            var r=Text(controlsPage.transform,right,new Vector2(390,380),new Vector2(205,-20),20);r.alignment=TextAlignmentOptions.TopLeft;r.lineSpacing=8;
            controlsBack=Button("BACK",controlsPage.transform,-260,ShowMain);panel.SetActive(false);
        }
        Button Button(string title,Transform parent,float y,UnityEngine.Events.UnityAction action){var rect=Rect(title,parent,new Vector2(380,55),new Vector2(0,y));var image=rect.gameObject.AddComponent<Image>();image.color=new Color(.1f,.32f,.38f);var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(action);rect.gameObject.AddComponent<HologramButtonFocus>();Text(rect,title,new Vector2(370,50),Vector2.zero,20);return button;}
    }
}
