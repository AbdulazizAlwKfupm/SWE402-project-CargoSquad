using System;
using System.Collections.Generic;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
namespace CargoSquad.Bunker
{
    [DefaultExecutionOrder(100),DisallowMultipleComponent]
    public sealed class BunkerSession:MonoBehaviour
    {
        [SerializeField] private PlayerController player;
        [SerializeField] private CargoExtraction mission;
        private CharacterSelection selection;
        private Health health;
        private PlayerWeapon weapon;
        private SurvivorArmor armor;
        private SurvivorInventory inventory;
        private string roundId;
        private int activeIndex;
        private SurvivorRecord activeRecord;
        private bool restoring,dirty;
        private float saveAt;
        private readonly Transform[] shelves=new Transform[3];
        private readonly TMP_Text[] shelfLabels=new TMP_Text[3];
        private Transform exit;
        private Material shelfMaterial,accentMaterial;
        private GameObject menu,restartDialog;private int restartIndex=-1;private Button restartCancel;
        private TMP_Text menuStatus;
        private Button firstButton;
        private string serviceNotice="";
        private bool wasLooking;
        public BunkerRepository Repository {get;private set;}
        public Supplies RecoveredThisRound {get;private set;}=new Supplies();
        public bool RoundActive {get;private set;}
        public Supplies SharedStorage {get{EnsureReady();return Repository.SharedStorage;}}
        public bool RestartChoiceOpen=>restartDialog && restartDialog.activeSelf;
        private GameObject resetDialog;private Button resetCancel;private bool resetting;
        public bool ResetChoiceOpen=>resetDialog && resetDialog.activeSelf;
        public int FullResetCount {get;private set;}
        public bool MenuOpen=>(menu && menu.activeSelf) || RestartChoiceOpen || ResetChoiceOpen;
        void Awake()=>EnsureReady();
        void EnsureReady()
        {
            if(Repository!=null)return;
            selection=GetComponent<CharacterSelection>();Repository=new BunkerRepository();
            health=player.GetComponent<Health>();weapon=player.GetComponent<PlayerWeapon>();armor=player.GetComponent<SurvivorArmor>();inventory=player.GetComponent<SurvivorInventory>();
        }
        void Start()
        {
            health.Changed+=OnHealth;armor.Changed+=OnChanged;weapon.Changed+=OnChanged;inventory.Changed+=OnChanged;
            if(mission){mission.ResultFinalized+=OnResult;mission.CargoDelivered+=OnCargoDelivered;}
        }
        public SurvivorRecord Record(int index)
        {
            EnsureReady();
            var definition=selection.GetVisual(index).Definition;var gun=weapon.GetDefinition((SurvivorKind)index);
            return Repository.Get((SurvivorKind)index,definition.MaxHealth,gun?gun.magazineCapacity:0,gun?gun.reserveAmmunition:0);
        }
        public bool CanDeploy(int index)=>Record(index).health>0;
        public void Prepare(int index) {selection.SelectCharacter(index);RefreshStorage();Repository.Save();}
        public void Launch(int index)
        {
            var record=Record(index);activeIndex=index;activeRecord=record;roundId=Guid.NewGuid().ToString("N");restoring=true;
            health.RestoreState(selection.GetVisual(index).Definition.MaxHealth,record.health);armor.RestoreState(record.armor);
            weapon.RestoreAmmo(record.magazine,record.reserve);inventory.RestoreState(record.carried);
            RecoveredThisRound=new Supplies();restoring=false;RoundActive=true;Repository.Save();if(menu)menu.SetActive(false);
        }
        void OnHealth(float current,float max)=>OnChanged();
        void OnChanged() {if(RoundActive && !restoring){CaptureLive();dirty=true;saveAt=Time.unscaledTime+.35f;}}
        void CaptureLive()
        {
            if(!RoundActive || restoring || activeRecord==null)return;
            if(health)activeRecord.health=health.Current;if(armor)activeRecord.armor=armor.Current;
            if(weapon){activeRecord.magazine=weapon.Magazine;activeRecord.reserve=weapon.Reserve;}
            if(inventory)activeRecord.carried=new Supplies {ammo=inventory.Supplies.ammo,armor=inventory.Supplies.armor,healing=inventory.Supplies.healing};
        }
        public void SaveCurrent()
        {
            if(!RoundActive || restoring)return;CaptureLive();Repository.Save();dirty=false;
        }
        void OnCargoDelivered(CargoItem cargo)
        {
            if(!RoundActive || !cargo || !cargo.IsDelivered)return;
            SaveCurrent();var kind=cargo.ResourceCategory switch {CargoResourceCategory.Ammo=>SupplyKind.Ammo,CargoResourceCategory.Armor=>SupplyKind.Armor,_=>SupplyKind.Healing};
            if(cargo.ResourceCategory==CargoResourceCategory.Unassigned && cargo.Definition)
                kind=cargo.Definition.Category==CargoCategory.Medical?SupplyKind.Healing:cargo.Definition.Category==CargoCategory.Survival?SupplyKind.Armor:SupplyKind.Ammo;
            int amount=cargo.ResourceAmount>0?cargo.ResourceAmount:kind==SupplyKind.Healing?2:kind==SupplyKind.Armor?25:24;
            if(Repository.CreditShared(roundId+":"+cargo.RewardId,kind,amount))RecoveredThisRound.Add(kind,amount);
        }
        public void BankCarriedSupplies()
        {
            if(!RoundActive || health.IsDead)return;
            var packed=inventory.DepositAll();var record=Record(activeIndex);
            foreach(SupplyKind kind in Enum.GetValues(typeof(SupplyKind))){SharedStorage.Add(kind,packed.Get(kind));RecoveredThisRound.Add(kind,packed.Get(kind));}
            SaveCurrent();
        }
        void OnResult(MissionResult result)
        {
            if(!RoundActive)return;SaveCurrent();
            if(result.Outcome==MissionOutcome.SurvivorKilled)
            {
                var record=Record(activeIndex);record.health=0;record.armor=0;record.magazine=record.reserve=0;record.carried=new Supplies();Repository.Save();
            }
            if(result.Outcome!=MissionOutcome.SurvivorKilled)BankCarriedSupplies();
            RoundActive=false;dirty=false;
        }
        public bool UseStored(SupplyKind kind)
        {
            if(RoundActive)return false;var record=Record(selection.SelectedIndex);
            bool used=kind==SupplyKind.Healing?Repository.Heal(record,selection.ActiveVisual.Definition.MaxHealth,true):kind==SupplyKind.Armor?Repository.EquipArmor(record,true):Repository.RefillAmmo(record,weapon.GetDefinition((SurvivorKind)selection.SelectedIndex).magazineCapacity,weapon.GetDefinition((SurvivorKind)selection.SelectedIndex).reserveAmmunition,true);
            serviceNotice=used?"Supplies consumed. Equipment updated.":"No supplies needed or not enough stock.";RefreshStorage();return used;
        }
        public bool Withdraw(SupplyKind kind)
        {
            if(RoundActive)return false;bool moved=Repository.Withdraw(Record(selection.SelectedIndex),kind,kind==SupplyKind.Healing?1:kind==SupplyKind.Armor?Mathf.Min(25,SharedStorage.armor):Mathf.Min(24,SharedStorage.ammo),true);serviceNotice=moved?"Supplies packed for the field.":"Not enough supplies in the shared bunker drawers.";RefreshStorage();return moved;
        }
        public string Status
        {
            get {EnsureReady();var r=Record(selection.SelectedIndex);return $"{selection.SelectedName.ToUpperInvariant()}  /  HP {r.health:0}   ARMOR {r.armor:0}   AMMO {r.magazine}/{r.reserve}";}
        }
        void Update()
        {
            if(dirty && Time.unscaledTime>=saveAt)SaveCurrent();
            if(!selection || selection.HasStarted || !selection.BasePreview)return;
            var lobby=selection.BasePreview;
            if(!exit)BuildRoom(lobby.Room);
            RefreshStorage();
            if(lobby.IsDeploying)return;
            if(ResetChoiceOpen)
            {
                if((Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonEast.wasPressedThisFrame))CloseResetChoice();return;
            }
            if(RestartChoiceOpen)
            {
                if((Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonEast.wasPressedThisFrame))CloseRestartChoice();return;
            }
            if(MenuOpen)
            {
                if((Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonEast.wasPressedThisFrame))CloseStorage();
                return;
            }
            Vector3 position=lobby.View.transform.position;
            for(int i=0;i<shelves.Length;i++)
            {
                Vector3 delta=shelves[i].position+Vector3.up-position;
                if(delta.magnitude<2.8f && Vector3.Dot(lobby.View.transform.forward,delta.normalized)>.5f)
                {
                    lobby.SetContextPrompt(PlayerInputContext.InteractHint+"  OPEN SURVIVOR STORAGE");
                    if((Keyboard.current!=null && Keyboard.current.eKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonWest.wasPressedThisFrame))OpenStorage();
                    return;
                }
            }
            if(Vector2.Distance(new Vector2(position.x,position.z),new Vector2(exit.position.x,exit.position.z))<.9f)
            {
                if(CanDeploy(selection.SelectedIndex))selection.StartSelectedCharacter();else lobby.SetContextPrompt("SURVIVOR DOWN  /  USE HEALING SUPPLIES OR CHOOSE ANOTHER SURVIVOR");
            }
        }
        void BuildRoom(Transform room)
        {
            shelfMaterial=HologramGeometry.Material(new Color(.07f,.12f,.15f));accentMaterial=HologramGeometry.Material(new Color(.2f,.85f,.9f));
            for(int i=0;i<3;i++)
            {
                var shelf=new GameObject(((SupplyKind)i).ToString()+" Storage").transform;shelf.SetParent(room,false);shelf.localPosition=new Vector3(i==0?-4.9f:i==1?4.9f:0,0,i==2?5.3f:2.4f);shelves[i]=shelf;
                HologramGeometry.Shape("Locker",shelf,PrimitiveType.Cube,new Vector3(0,.7f,0),new Vector3(1.5f,1.4f,.55f),shelfMaterial);
                for(int row=0;row<3;row++)HologramGeometry.Shape("Supply Drawer",shelf,PrimitiveType.Cube,new Vector3(0,.3f+row*.4f,-.31f),new Vector3(1.3f,.28f,.06f),accentMaterial);
                shelfLabels[i]=WorldLabel(shelf,new Vector3(0,1.65f,-.35f));
            }
            exit=new GameObject("Field Deployment").transform;exit.SetParent(room,false);exit.localPosition=new Vector3(0,0,-3.45f);
            HologramGeometry.Ring("Exit",exit,1,.04f,accentMaterial);WorldLabel(exit,new Vector3(0,1.2f,0)).text="ENTER THE FIELD";
            BuildCredits(room);
            foreach(var t in room.GetComponentsInChildren<Transform>(true))t.gameObject.layer=29;
        }
        void BuildCredits(Transform room)
        {
            var panel=new GameObject("Creator Credits").transform;panel.SetParent(room,false);panel.localPosition=new Vector3(-5.85f,2.6f,2);panel.localRotation=Quaternion.Euler(0,90,0);
            HologramGeometry.Shape("Credits wall panel",panel,PrimitiveType.Cube,Vector3.zero,new Vector3(4.55f,1.5f,.08f),shelfMaterial);
            HologramGeometry.Shape("Credits accent",panel,PrimitiveType.Cube,new Vector3(0,.71f,.06f),new Vector3(4.4f,.025f,.025f),accentMaterial);
            var obj=new GameObject("Created and designed by");obj.transform.SetParent(panel,false);obj.transform.localPosition=new Vector3(0,0,.06f);obj.transform.localRotation=Quaternion.Euler(0,180,0);
            var text=obj.AddComponent<TextMeshPro>();text.font=UiTypography.Font;text.fontSize=1.8f;text.alignment=TextAlignmentOptions.Center;text.rectTransform.sizeDelta=new Vector2(4.3f,1.35f);text.color=new Color(.7f,.95f,1);text.text="Created and designed by:\nAbdulaziz Alwarthan -\nOmar Alshehri - Ali Aloryd";
            var logo=new GameObject("CargoSquad Logo").transform;logo.SetParent(room,false);logo.position=panel.TransformPoint(new Vector3(2.9f,0,.07f));logo.rotation=panel.rotation;
            var outline=logo.gameObject.AddComponent<LineRenderer>();outline.useWorldSpace=false;outline.loop=true;outline.positionCount=6;outline.widthMultiplier=.035f;outline.sharedMaterial=accentMaterial;
            for(int i=0;i<6;i++){float angle=(30+i*60)*Mathf.Deg2Rad;outline.SetPosition(i,new Vector3(Mathf.Cos(angle)*.56f,Mathf.Sin(angle)*.56f,0));}
            HologramGeometry.Shape("Cargo crate",logo,PrimitiveType.Cube,Vector3.zero,new Vector3(.55f,.5f,.1f),accentMaterial);
            HologramGeometry.Shape("Crate band",logo,PrimitiveType.Cube,new Vector3(0,0,.065f),new Vector3(.09f,.5f,.025f),shelfMaterial);
            HologramGeometry.Shape("Crate band",logo,PrimitiveType.Cube,new Vector3(0,0,.065f),new Vector3(.55f,.08f,.025f),shelfMaterial);
        }
        TMP_Text WorldLabel(Transform parent,Vector3 position)
        {
            var obj=new GameObject("Supply Count");obj.transform.SetParent(parent,false);obj.transform.localPosition=position;
            var text=obj.AddComponent<TextMeshPro>();text.transform.rotation=selection.BasePreview.View.transform.rotation;text.font=UiTypography.Font;text.fontSize=1.5f;text.alignment=TextAlignmentOptions.Center;text.rectTransform.sizeDelta=new Vector2(3,1);text.color=Color.white;return text;
        }
        void RefreshStorage()
        {
            if(!selection)return;if(selection.BasePreview)selection.BasePreview.RefreshSelection();var record=Record(selection.SelectedIndex);
            for(int i=0;i<3;i++)if(shelfLabels[i])
            {
                shelfLabels[i].text=((SupplyKind)i).ToString().ToUpperInvariant()+"\n"+SharedStorage.Get((SupplyKind)i);
                if(selection.BasePreview)
                {
                    var camera=selection.BasePreview.View.transform;
                    // Drawer fronts and TMP text face local -Z. Turn the visible side toward the viewer.
                    Vector3 away=Vector3.ProjectOnPlane(shelves[i].position-camera.position,Vector3.up);
                    if(away.sqrMagnitude>.001f)shelves[i].rotation=Quaternion.LookRotation(away,Vector3.up);
                    away=shelfLabels[i].transform.position-camera.position;
                    if(away.sqrMagnitude>.001f)shelfLabels[i].transform.rotation=Quaternion.LookRotation(away,Vector3.up);
                }
            }
            if(menuStatus)menuStatus.text=Status+$"\nSHARED BUNKER  Ammo {SharedStorage.ammo} / Armor {SharedStorage.armor} / Healing {SharedStorage.healing}\nPACK  Ammo {record.carried.ammo} / Armor {record.carried.armor} / Healing {record.carried.healing}\n{serviceNotice}\n{PlayerInputContext.MenuHint}";
        }
        public bool ResetDefeatedSurvivor(int index)
        {
            if(RoundActive || index<0 || index>=selection.SurvivorCount || CanDeploy(index))return false;
            var weaponDefinition=weapon.GetDefinition((SurvivorKind)index);
            Repository.ResetSurvivorProfile(Record(index),selection.GetVisual(index).Definition.MaxHealth,weaponDefinition.magazineCapacity,weaponDefinition.reserveAmmunition);RefreshStorage();return true;
        }
        public static string RestartMessage(string survivor)=>$"{survivor} has died. Restarting will reset ALL four survivors, bunker resources, collected items, and mission progress. All survivors will return to full health. Do you want to restart the entire game?";
        public void OpenRestartChoice(int index)
        {
            if(RoundActive || CanDeploy(index) || MenuOpen)return;restartIndex=index;selection.SelectCharacter(index);
            if(!restartDialog)BuildRestartChoice();
            restartDialog.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Reset details").text=RestartMessage(selection.GetName(index));
            selection.BasePreview.SetInputEnabled(false);restartDialog.SetActive(true);EventSystem.current?.SetSelectedGameObject(restartCancel.gameObject);
        }
        public void CloseRestartChoice()
        {
            if(restartDialog)restartDialog.SetActive(false);if(selection.BasePreview)selection.BasePreview.SetInputEnabled(true);EventSystem.current?.SetSelectedGameObject(null);
        }
        public void ConfirmRestartChoice()
        {
            // A dead survivor ends the run: confirming starts a whole new game through the same reset as "Reset All Progress".
            // No automatic deployment; the player returns to normal selection and walks into any hologram when ready.
            if(!RestartChoiceOpen || !ResetAllProgress())return;
            CloseRestartChoice();selection.SelectCharacter(restartIndex);RefreshStorage();
        }
        /// <summary>One authoritative new-game reset: all four survivors, shared drawers and credited mission rewards return to the
        /// first-launch state. Settings (volume, graphics, controls) live outside the bunker save and are untouched.</summary>
        public bool ResetAllProgress()
        {
            if(RoundActive || resetting)return false;
            resetting=true;
            try
            {
                Repository.ResetAllProgress();activeRecord=null;dirty=false;RecoveredThisRound=new Supplies();
                // Recreate each profile through the same lazy path a first launch uses, then persist the fresh roster.
                for(int i=0;i<selection.SurvivorCount;i++)Record(i);
                Repository.Save();FullResetCount++;serviceNotice="";RefreshStorage();return true;
            }
            finally{resetting=false;}
        }
        public void OpenResetChoice()
        {
            if(RoundActive || resetting || RestartChoiceOpen || ResetChoiceOpen)return;
            if(menu)menu.SetActive(false);if(!resetDialog)BuildResetChoice();
            selection.BasePreview.SetInputEnabled(false);resetDialog.SetActive(true);EventSystem.current?.SetSelectedGameObject(resetCancel.gameObject);
        }
        public void CloseResetChoice()
        {
            if(resetDialog)resetDialog.SetActive(false);if(selection.BasePreview)selection.BasePreview.SetInputEnabled(true);EventSystem.current?.SetSelectedGameObject(null);
        }
        public void ConfirmResetChoice()
        {
            if(!ResetChoiceOpen || !ResetAllProgress())return;
            CloseResetChoice();selection.SelectCharacter(selection.SelectedIndex);RefreshStorage();
        }
        void BuildResetChoice()
        {
            resetDialog=new GameObject("Start a new game",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));resetDialog.layer=5;resetDialog.transform.SetParent(transform,false);
            resetDialog.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;resetDialog.GetComponent<Canvas>().sortingOrder=145;
            var scaler=resetDialog.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var shade=Rect("Shade",resetDialog.transform,Vector2.zero,Vector2.zero);shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.gameObject.AddComponent<Image>().color=new Color(.015f,.03f,.045f,.97f);
            UiTypography.Apply(Rect("Reset title",resetDialog.transform,new Vector2(800,50),new Vector2(0,190)).gameObject,"Start a New Game?",32,Color.white);
            UiTypography.Apply(Rect("Reset details",resetDialog.transform,new Vector2(760,130),new Vector2(0,90)).gameObject,"This will permanently reset the progress of all four survivors, your bunker, resources, and completed missions. Everything will return to its original starting state.",22,Color.white);
            // Cancel sits first and holds focus, so a stray confirm press never wipes progress.
            foreach(bool confirm in new[]{false,true})
            {
                var row=Rect(confirm?"Reset Everything":"Cancel",resetDialog.transform,new Vector2(420,55),new Vector2(0,confirm?-100:-25));var image=row.gameObject.AddComponent<Image>();image.color=confirm?new Color(.35f,.17f,.08f):new Color(.08f,.25f,.3f);
                var button=row.gameObject.AddComponent<Button>();button.targetGraphic=image;row.gameObject.AddComponent<HologramButtonFocus>();UiTypography.Apply(Rect("Label",row,new Vector2(400,50),Vector2.zero).gameObject,confirm?"Reset Everything":"Cancel",22,Color.white);
                if(confirm)button.onClick.AddListener(ConfirmResetChoice);else{resetCancel=button;button.onClick.AddListener(CloseResetChoice);}
            }
            resetDialog.SetActive(false);
        }
        void BuildRestartChoice()
        {
            restartDialog=new GameObject("Restart defeated survivor",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));restartDialog.layer=5;restartDialog.transform.SetParent(transform,false);
            restartDialog.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;restartDialog.GetComponent<Canvas>().sortingOrder=145;
            var scaler=restartDialog.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var shade=Rect("Shade",restartDialog.transform,Vector2.zero,Vector2.zero);shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.gameObject.AddComponent<Image>().color=new Color(.015f,.03f,.045f,.97f);
            UiTypography.Apply(Rect("Reset title",restartDialog.transform,new Vector2(800,50),new Vector2(0,215)).gameObject,"Start a New Game?",32,Color.white);
            UiTypography.Apply(Rect("Reset details",restartDialog.transform,new Vector2(780,170),new Vector2(0,90)).gameObject,"",22,Color.white);
            foreach(bool confirm in new[]{true,false})
            {
                var row=Rect(confirm?"Reset Entire Game":"Cancel",restartDialog.transform,new Vector2(420,55),new Vector2(0,confirm?-65:-140));var image=row.gameObject.AddComponent<Image>();image.color=confirm?new Color(.35f,.17f,.08f):new Color(.08f,.25f,.3f);
                var button=row.gameObject.AddComponent<Button>();button.targetGraphic=image;row.gameObject.AddComponent<HologramButtonFocus>();UiTypography.Apply(Rect("Label",row,new Vector2(400,50),Vector2.zero).gameObject,confirm?"Reset Entire Game":"Cancel",22,Color.white);
                if(confirm)button.onClick.AddListener(ConfirmRestartChoice);else{restartCancel=button;button.onClick.AddListener(CloseRestartChoice);}
            }
            restartDialog.SetActive(false);
        }
        public void OpenStorage()
        {
            if(RoundActive)return;if(!menu)BuildMenu();wasLooking=selection.BasePreview.IsLooking;selection.BasePreview.SetInputEnabled(false);menu.SetActive(true);RefreshStorage();EventSystem.current?.SetSelectedGameObject(firstButton.gameObject);
        }
        public void CloseStorage() {if(menu)menu.SetActive(false);if(selection.BasePreview)selection.BasePreview.SetInputEnabled(true);EventSystem.current?.SetSelectedGameObject(null);}
        void BuildMenu()
        {
            menu=new GameObject("Survivor Supplies",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler),typeof(GraphicRaycaster));menu.layer=5;menu.transform.SetParent(transform,false);
            var canvas=menu.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=120;
            var scaler=menu.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var panel=Rect("Storage",menu.transform,new Vector2(650,680),Vector2.zero);var image=panel.gameObject.AddComponent<Image>();image.color=new Color(.02f,.045f,.06f,.98f);
            menuStatus=UiTypography.Apply(Rect("Stock",panel,new Vector2(600,150),new Vector2(0,205)).gameObject,"",20,Color.white);
            string[] names={"Heal +25 HP","Equip up to 25 Armor","Replenish Ammunition","Pack 1 Healing Supply","Pack up to 25 Armor","Pack up to 24 Ammunition","Close"};
            for(int i=0;i<names.Length;i++)
            {
                int action=i;var row=Rect(names[i],panel,new Vector2(540,43),new Vector2(0,88-i*52));var bg=row.gameObject.AddComponent<Image>();bg.color=new Color(.1f,.25f,.28f);
                var button=row.gameObject.AddComponent<Button>();row.gameObject.AddComponent<HologramButtonFocus>();button.targetGraphic=bg;UiTypography.Apply(Rect("Label",row,new Vector2(520,40),Vector2.zero).gameObject,names[i],19,Color.white);
                if(i==0)firstButton=button;
                button.onClick.AddListener(()=>{if(action==6)CloseStorage();else if(action<3)UseStored(action==0?SupplyKind.Healing:action==1?SupplyKind.Armor:SupplyKind.Ammo);else Withdraw(action==3?SupplyKind.Healing:action==4?SupplyKind.Armor:SupplyKind.Ammo);});
            }
            // Destructive action: separated below Close, warning colored, and always behind the "Start a New Game?" confirmation.
            var reset=Rect("Reset All Progress",panel,new Vector2(540,40),new Vector2(0,-292));var resetBg=reset.gameObject.AddComponent<Image>();resetBg.color=new Color(.35f,.17f,.08f);
            var resetButton=reset.gameObject.AddComponent<Button>();reset.gameObject.AddComponent<HologramButtonFocus>();resetButton.targetGraphic=resetBg;UiTypography.Apply(Rect("Label",reset,new Vector2(520,38),Vector2.zero).gameObject,"Reset All Progress",18,Color.white);
            resetButton.onClick.AddListener(OpenResetChoice);
        }
        RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 position)
        {
            var obj=new GameObject(name,typeof(RectTransform));obj.layer=5;var rect=obj.GetComponent<RectTransform>();rect.SetParent(parent,false);rect.sizeDelta=size;rect.anchoredPosition=position;return rect;
        }
        void OnApplicationPause(bool pause){if(pause)SaveCurrent();}
        void OnApplicationQuit()=>SaveCurrent();
        void OnDestroy()
        {
            SaveCurrent();
            if(health)health.Changed-=OnHealth;if(armor)armor.Changed-=OnChanged;if(weapon)weapon.Changed-=OnChanged;if(inventory)inventory.Changed-=OnChanged;
            if(mission){mission.ResultFinalized-=OnResult;mission.CargoDelivered-=OnCargoDelivered;}
            if(shelfMaterial)Destroy(shelfMaterial);if(accentMaterial)Destroy(accentMaterial);
        }
    }
}
