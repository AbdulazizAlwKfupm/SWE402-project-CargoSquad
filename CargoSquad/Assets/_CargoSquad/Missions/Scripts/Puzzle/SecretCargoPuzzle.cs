using System.Linq;
using CargoSquad.AI;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
namespace CargoSquad.Missions
{
    [DefaultExecutionOrder(-50),DisallowMultipleComponent]
    public sealed class SecretCargoPuzzle:MonoBehaviour
    {
        [SerializeField] SeededMapGenerator generator;[SerializeField]CargoItem reward;[SerializeField]CargoExtraction mission;[SerializeField]PlayerController player;[SerializeField]CharacterSelection selection;
        [SerializeField]BoxCollider ground;[SerializeField,Min(.5f)]float interactionRange=2.6f;[SerializeField,Range(0,1)]float enemyFragmentChance=.5f;[SerializeField,Min(3)]float carrierFallbackSeconds=24;
        readonly int[] code=new int[4];readonly bool[] found=new bool[4];readonly CodeFragmentPickup[] notes=new CodeFragmentPickup[4];
        bool initialized,opened,ownsPause,carrierAssigned,carrierDropped;float oldScale,roundStarted=-1;CursorLockMode oldLock;bool oldCursor;
        GameObject panel;ReservePackageRoom packageRoom;TMP_Text status,worldStatus,entryText,help;Button firstButton;string entry="";Material bodyMaterial,signalMaterial;EnemySpawnDirector director;Health carrier;
        public const string PuzzleTitle="SEALED RESERVE / THE LOST ACCESS CODE";
        public bool Unlocked {get;private set;}public int UnlockCount {get;private set;}public CargoItem Reward=>reward;public bool PanelOpen=>opened;public int Progress=>found.Count(x=>x);public bool IsFragmentCollected(int slot)=>slot>=0 && slot<found.Length && found[slot];public bool EnemyFragmentRound {get;private set;}public bool NeedsCarrier=>EnemyFragmentRound && !found[3] && !carrierDropped;public bool CarrierFragmentOnGround=>carrierDropped && !found[3];
        public string Code=>string.Concat(code.Select(x=>x.ToString()));public string KnownCode=>string.Join("  ",code.Select((x,i)=>$"{i+1}:{(found[i]?x.ToString():"?")}"));public string Entry=>entry;public PlayerController Player=>player;public Vector3 PlayerPosition=>player.GetComponent<Rigidbody>().position;
        public bool GameplayActive=>initialized && selection.HasStarted && !mission.IsComplete && !player.GetComponent<Health>().IsDead && Time.timeScale>0;
        public ReservePackageRoom PackageRoom=>packageRoom;public Vector3 InteractionPoint=>packageRoom?packageRoom.Approach:transform.position+Vector3.forward*1.5f;public Health Carrier=>carrier;public CodeFragmentPickup[] Fragments=>(CodeFragmentPickup[])notes.Clone();
        void Start()
        {
            var random=new System.Random(generator.Plan.Seed^0x4A71);for(int i=0;i<4;i++)code[i]=random.Next(0,10);EnemyFragmentRound=random.NextDouble()<enemyFragmentChance;
            reward.gameObject.SetActive(false);player.GetComponent<CargoInteractor>().RegisterCargo(reward);
            bodyMaterial=HologramGeometry.Material(new Color(.06f,.13f,.16f));signalMaterial=HologramGeometry.Material(new Color(1,.65f,.15f));
            packageRoom=gameObject.AddComponent<ReservePackageRoom>();
            if(!packageRoom.Build(generator,ground,PlayerPosition,bodyMaterial,signalMaterial)){Debug.LogError("No clear reachable site for the password package room.",this);enabled=false;return;}
            reward.transform.position=packageRoom.PackagePosition;
            var obj=new GameObject("Access code door label");obj.transform.SetParent(transform,false);obj.transform.localPosition=Vector3.up*3.2f;worldStatus=obj.AddComponent<TextMeshPro>();worldStatus.font=UiTypography.Font;worldStatus.fontSize=1.6f;worldStatus.rectTransform.sizeDelta=new Vector2(5,1.2f);worldStatus.alignment=TextAlignmentOptions.Center;worldStatus.color=new Color(1,.8f,.4f);worldStatus.text="SEALED PACKAGE ROOM\nFIND 4 CODE FRAGMENTS";
            director=FindFirstObjectByType<EnemySpawnDirector>();if(director)director.EnemySpawned+=OnEnemySpawned;initialized=true;
        }
        void Update()
        {
            ContextInteraction.Prompt=null;if(worldStatus && Camera.main)worldStatus.transform.rotation=Quaternion.LookRotation(worldStatus.transform.position-Camera.main.transform.position);
            if(opened)
            {
                if(help)help.text=PlayerInputContext.MenuHint+" / Type digits or use the keypad";
                var key=Keyboard.current;
                if((key!=null && key.escapeKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonEast.wasPressedThisFrame)){Close();return;}
                if(key!=null)
                {
                    var digits=new[]{key.digit0Key,key.digit1Key,key.digit2Key,key.digit3Key,key.digit4Key,key.digit5Key,key.digit6Key,key.digit7Key,key.digit8Key,key.digit9Key};
                    for(int i=0;i<10;i++)if(digits[i].wasPressedThisFrame)EnterDigit(i);
                    if(key.backspaceKey.wasPressedThisFrame)Backspace();if(key.enterKey.wasPressedThisFrame)SubmitCode();
                }
                return;
            }
            if(!GameplayActive || Unlocked)return;if(roundStarted<0)roundStarted=Time.time;
            for(int i=0;i<4;i++)if(!found[i] && !notes[i] && (i<3 || !EnemyFragmentRound || carrierDropped))SpawnNote(i);
            if(EnemyFragmentRound && !found[3] && !notes[3] && ((!carrierAssigned && Time.time-roundStarted>carrierFallbackSeconds) || (carrierAssigned && !carrier)))DropCarrierFragment(InteractionPoint);
            if(Vector3.Distance(PlayerPosition,InteractionPoint+Vector3.up)>interactionRange)return;ContextInteraction.Prompt=PlayerInputContext.InteractHint+" ENTER RESERVE CODE";
            if(ContextInteraction.Claim(PlayerInputContext.InteractPressed))Open();
        }
        void SpawnNote(int slot,Vector3? requested=null)
        {
            if(found[slot] || notes[slot])return;Vector3 point;
            if(requested.HasValue && NavMesh.SamplePosition(requested.Value,out var close,2,NavMesh.AllAreas))point=close.position;
            else if(!FieldPlacement.TryFind(ground,PlayerPosition,out point))return;
            if(!requested.HasValue)foreach(var note in notes)if(note && Vector3.Distance(note.transform.position,point)<3)return;
            var obj=new GameObject("Access fragment "+(slot+1));obj.transform.SetParent(transform,true);obj.transform.position=point;notes[slot]=obj.AddComponent<CodeFragmentPickup>();notes[slot].Initialize(this,slot,code[slot]);
        }
        void OnEnemySpawned(Health enemy)
        {
            if(!EnemyFragmentRound || carrierAssigned || carrierDropped || Unlocked || !enemy)return;carrierAssigned=true;carrier=enemy;enemy.gameObject.AddComponent<CodeCarrierMarker>().Initialize(this);
        }
        public void DropCarrierFragment(Vector3 position){if(carrierDropped || found[3] || mission.IsComplete)return;carrierDropped=true;SpawnNote(3,position);}
        public bool CollectFragment(int slot)
        {
            if(!GameplayActive || slot<0 || slot>=4 || found[slot] || Unlocked)return false;found[slot]=true;Refresh();return true;
        }
        public bool Open()
        {
            if(!GameplayActive || Unlocked || opened || Vector3.Distance(PlayerPosition,InteractionPoint+Vector3.up)>interactionRange)return false;
            if(!panel)BuildPanel();oldScale=Time.timeScale;oldLock=Cursor.lockState;oldCursor=Cursor.visible;Time.timeScale=0;ownsPause=true;opened=true;entry="";panel.SetActive(true);Cursor.lockState=CursorLockMode.None;Cursor.visible=true;EventSystem.current?.SetSelectedGameObject(firstButton.gameObject);Refresh();return true;
        }
        public void EnterDigit(int digit){if((Keyboard.current!=null && Keyboard.current.enterKey.wasPressedThisFrame) || !opened || Unlocked || digit<0 || digit>9 || entry.Length>=4)return;entry+=digit;Refresh();}
        public void Backspace(){if(entry.Length>0)entry=entry.Substring(0,entry.Length-1);Refresh();}
        public bool SubmitCode()
        {
            if(!opened || Unlocked)return false;
            if(Progress<4){status.text="ACCESS DENIED / Find all four fragments first.\n"+KnownCode;entry="";DrawEntry();return false;}
            if(entry!=Code){status.text="INCORRECT CODE / Try again.\n"+KnownCode;entry="";DrawEntry();return false;}
            Unlocked=true;UnlockCount++;packageRoom.Open();reward.transform.position=packageRoom.PackagePosition;reward.gameObject.SetActive(true);worldStatus.text="RESERVE UNLOCKED";worldStatus.color=new Color(.3f,1,.6f);Refresh();return true;
        }
        void DrawEntry(){if(entryText)entryText.text=string.Join(" ",Enumerable.Range(0,4).Select(i=>i<entry.Length?entry[i].ToString():"_"));}
        void Refresh(){if(status)status.text=Unlocked?"CACHE UNLOCKED / Carry the reserve package to extraction.":$"FRAGMENTS {Progress}/4\n{KnownCode}";DrawEntry();}
        public void Close(){if(!opened)return;opened=false;if(panel)panel.SetActive(false);if(ownsPause){Time.timeScale=oldScale;ownsPause=false;}Cursor.lockState=oldLock;Cursor.visible=oldCursor;EventSystem.current?.SetSelectedGameObject(null);}
        void BuildPanel()
        {
            panel=new GameObject("Reserve Code Keypad",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));panel.layer=5;panel.transform.SetParent(transform,false);var canvas=panel.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=125;var scaler=panel.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var shade=Rect("Keypad backdrop",panel.transform,Vector2.zero,Vector2.zero);shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;shade.gameObject.AddComponent<Image>().color=new Color(.015f,.03f,.04f,.97f);
            var box=Rect("Code Panel",panel.transform,new Vector2(650,660),Vector2.zero);box.gameObject.AddComponent<Image>().color=new Color(.02f,.045f,.065f,.99f);
            UiTypography.Apply(Rect("Title",box,new Vector2(600,50),new Vector2(0,285)).gameObject,"SEALED RESERVE / ACCESS CODE",26,Color.white);
            status=UiTypography.Apply(Rect("Status",box,new Vector2(600,65),new Vector2(0,220)).gameObject,"",20,new Color(.6f,1,.8f));entryText=UiTypography.Apply(Rect("Entered Code",box,new Vector2(500,60),new Vector2(0,145)).gameObject,"",36,Color.white);
            for(int n=0;n<12;n++)
            {
                int value=n;string title=n<9?(n+1).ToString():n==9?"DELETE":n==10?"0":"ENTER";var button=MakeButton(title,box,new Vector2((n%3-1)*180,65-n/3*73),new Vector2(164,60));if(n==0)firstButton=button;
                button.onClick.AddListener(()=>{if(value==9)Backspace();else if(value==11)SubmitCode();else EnterDigit(value==10?0:value+1);});
            }
            MakeButton("BACK",box,new Vector2(0,-270),new Vector2(230,45)).onClick.AddListener(Close);
            help=UiTypography.Apply(Rect("Input hints",box,new Vector2(600,25),new Vector2(0,-310)).gameObject,"",15,new Color(.65f,.85f,.9f));
        }
        Button MakeButton(string title,Transform parent,Vector2 pos,Vector2 size){var rect=Rect(title,parent,size,pos);var image=rect.gameObject.AddComponent<Image>();image.color=new Color(.1f,.26f,.3f);var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;rect.gameObject.AddComponent<HologramButtonFocus>();UiTypography.Apply(Rect("Label",rect,size,Vector2.zero).gameObject,title,22,Color.white);return button;}
        RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 position){var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.gameObject.layer=5;rect.SetParent(parent,false);rect.sizeDelta=size;rect.anchoredPosition=position;return rect;}
        void OnDestroy(){Close();if(director)director.EnemySpawned-=OnEnemySpawned;if(bodyMaterial)Destroy(bodyMaterial);if(signalMaterial)Destroy(signalMaterial);}
    }
}
