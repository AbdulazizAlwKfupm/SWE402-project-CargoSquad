using System.Linq;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
namespace CargoSquad.UI
{
    /// <summary>Compact schematic of the actual generated map, using real NavMesh routes instead of straight-line shortcuts.</summary>
    public sealed class ObjectiveMiniMap:MonoBehaviour
    {
        CharacterSelection selection;SeededMapGenerator generator;PlayerController player;CargoExtraction mission;SecretCargoPuzzle puzzle;GameObject canvas;ObjectiveMapGraphic graphic;float nextRoute,nextDraw;RectTransform chart;TMP_Text packageLabel,roomLabel,reserveLabel;readonly TMP_Text[] fragmentLabels=new TMP_Text[4];
        public Vector3 StartPoint {get;private set;}public Vector3 CargoPoint {get;private set;}public Vector3 HelicopterPoint {get;private set;}
        public Vector3[] RouteToCargo {get;private set;}=System.Array.Empty<Vector3>();public Vector3[] RouteToHelicopter {get;private set;}=System.Array.Empty<Vector3>();
        public bool Ready=>RouteToCargo.Length>1 && RouteToHelicopter.Length>1;public RectTransform Panel {get;private set;}public SeededMapGenerator Generator=>generator;public SecretCargoPuzzle Puzzle=>puzzle;
        public Vector3 PlayerPoint=>player.GetComponent<Rigidbody>().position;
        public Bounds Area {get;private set;}
        public Vector3 PackagePoint=>generator.MissionCargo.transform.position;
        public bool PackageAvailable=>!generator.MissionCargo.IsDelivered && !generator.MissionCargo.IsDestroyed;
        public int VisibleFragmentCount=>fragmentLabels.Count(label=>label && label.gameObject.activeSelf);
        public Vector3[] VisibleFragmentPoints {get;private set;}=System.Array.Empty<Vector3>();
        public Vector2 ToMap(Vector3 position){float scale=Mathf.Min(chart.rect.width/Area.size.x,chart.rect.height/Area.size.z);return new Vector2(position.x-Area.center.x,position.z-Area.center.z)*scale;}
        void Start()
        {
            selection=GetComponent<CharacterSelection>();generator=FindFirstObjectByType<SeededMapGenerator>();player=FindFirstObjectByType<PlayerController>();mission=FindFirstObjectByType<CargoExtraction>();puzzle=FindFirstObjectByType<SecretCargoPuzzle>();
            StartPoint=PlayerPoint;CargoPoint=generator.Plan.CargoPosition;HelicopterPoint=mission.transform.position;Area=GameObject.Find("Ground").GetComponent<BoxCollider>().bounds;
            canvas=new GameObject("Objective Mini Map",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));canvas.layer=5;canvas.transform.SetParent(transform,false);canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;canvas.GetComponent<Canvas>().sortingOrder=92;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            Panel=Rect("Compact objective map",canvas.transform,new Vector2(220,176),new Vector2(-16,78));Panel.anchorMin=Panel.anchorMax=Panel.pivot=new Vector2(1,0);var image=Panel.gameObject.AddComponent<Image>();image.color=new Color(.02f,.045f,.06f,.9f);image.raycastTarget=false;
            UiTypography.Apply(Rect("Map title",Panel,new Vector2(200,20),new Vector2(110,161)).gameObject,"ROUTE MAP / N",12,new Color(.55f,.85f,.9f));
            chart=Rect("Map drawing",Panel,new Vector2(200,110),new Vector2(110,94));graphic=chart.gameObject.AddComponent<ObjectiveMapGraphic>();graphic.Map=this;graphic.raycastTarget=false;
            UiTypography.Apply(Rect("Map legend",Panel,new Vector2(208,32),new Vector2(110,18)).gameObject,"S Start   <color=#FFD45B>P</color> Package   <color=#75F3A4>H</color> Heli\n<color=#C4A0FF>K</color> Room / R Reserve   1-4 Fragments",10,Color.white);
            packageLabel=MarkerLabel("Package marker","P",new Color(1,.85f,.3f));roomLabel=MarkerLabel("Code room marker","K",new Color(.8f,.65f,1));reserveLabel=MarkerLabel("Reserve package marker","R",new Color(.9f,.6f,1));
            MarkerLabel("Start marker","S",new Color(.4f,.9f,1)).rectTransform.anchoredPosition=ToMap(StartPoint)+Vector2.up*7;
            MarkerLabel("Helicopter marker","H",new Color(.4f,1,.65f)).rectTransform.anchoredPosition=ToMap(HelicopterPoint)+Vector2.up*7;
            for(int i=0;i<4;i++){fragmentLabels[i]=MarkerLabel("Fragment marker "+(i+1),(i+1).ToString(),new Color(1,.75f,.25f));fragmentLabels[i].gameObject.SetActive(false);}

        }
        void Update()
        {
            if(!canvas)return;canvas.SetActive(selection.HasStarted && !mission.IsComplete);if(!selection.HasStarted)return;
            if(Time.unscaledTime>=nextRoute){nextRoute=Time.unscaledTime+1;RouteToCargo=FindRoute(StartPoint,CargoPoint);RouteToHelicopter=FindRoute(CargoPoint,HelicopterPoint);}
            if(Time.unscaledTime>=nextDraw){nextDraw=Time.unscaledTime+.1f;RefreshMarkers();graphic.SetVerticesDirty();}
        }
        TMP_Text MarkerLabel(string name,string text,Color color)
        {
            var rect=Rect(name,chart,new Vector2(20,14),Vector2.zero);rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);var label=UiTypography.Apply(rect.gameObject,text,10,color);label.fontStyle=FontStyles.Bold;return label;
        }
        void RefreshMarkers()
        {
            packageLabel.gameObject.SetActive(PackageAvailable);packageLabel.rectTransform.anchoredPosition=ToMap(PackagePoint)+Vector2.up*7;
            if(!puzzle)return;roomLabel.rectTransform.anchoredPosition=ToMap(puzzle.InteractionPoint)+Vector2.up*7;reserveLabel.gameObject.SetActive(puzzle.Unlocked && !puzzle.Reward.IsDelivered && !puzzle.Reward.IsDestroyed);reserveLabel.rectTransform.anchoredPosition=ToMap(puzzle.Reward.transform.position)+Vector2.up*7;var notes=puzzle.Fragments;var points=new System.Collections.Generic.List<Vector3>();
            for(int i=0;i<4;i++)
            {
                bool onEnemy=i==3 && puzzle.NeedsCarrier && puzzle.Carrier && !puzzle.Carrier.IsDead;
                bool active=notes[i] && !puzzle.IsFragmentCollected(i) && !notes[i].Collected && notes[i].gameObject.activeInHierarchy;
                fragmentLabels[i].gameObject.SetActive(active || onEnemy);if(!active && !onEnemy)continue;
                var point=onEnemy?puzzle.Carrier.transform.position:notes[i].transform.position;points.Add(point);fragmentLabels[i].rectTransform.anchoredPosition=ToMap(point)+Vector2.up*6;fragmentLabels[i].text=onEnemy?"4!":(i+1).ToString();fragmentLabels[i].color=onEnemy?new Color(1,.5f,.3f):new Color(1,.75f,.25f);
            }
            VisibleFragmentPoints=points.ToArray();
        }
        Vector3[] FindRoute(Vector3 from,Vector3 to)
        {
            from.y=to.y=Area.max.y;var path=new NavMeshPath();if(!NavMesh.SamplePosition(from,out var a,1.5f,NavMesh.AllAreas) || !NavMesh.SamplePosition(to,out var b,1.5f,NavMesh.AllAreas) || !NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete)return System.Array.Empty<Vector3>();return path.corners;
        }
        static RectTransform Rect(string name,Transform parent,Vector2 size,Vector2 pos){var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.gameObject.layer=5;rect.SetParent(parent,false);rect.anchorMin=rect.anchorMax=Vector2.zero;rect.sizeDelta=size;rect.anchoredPosition=pos;return rect;}
    }
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ObjectiveMapGraphic:MaskableGraphic
    {
        public ObjectiveMiniMap Map;
        Vector2 Point(Vector3 position){var bounds=Map.Area;float scale=Mathf.Min(rectTransform.rect.width/bounds.size.x,rectTransform.rect.height/bounds.size.z);return new Vector2(position.x-bounds.center.x,position.z-bounds.center.z)*scale;}
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();if(!Map || Map.Generator==null)return;
            var grey=new Color(.23f,.37f,.4f,.75f);foreach(var binding in Map.Generator.Bindings)
            {
                var module=binding.module;if(module.PresentationOnly)continue;var b=module.Footprint;var corners=new[]{new Vector3(b.min.x,0,b.min.z),new Vector3(b.max.x,0,b.min.z),new Vector3(b.max.x,0,b.max.z),new Vector3(b.min.x,0,b.max.z)};
                for(int i=0;i<4;i++)Line(mesh,Point(module.transform.TransformPoint(corners[i])),Point(module.transform.TransformPoint(corners[(i+1)%4])),.65f,grey);
            }
            DrawRoute(mesh,Map.RouteToCargo,new Color(.25f,.8f,.95f));DrawRoute(mesh,Map.RouteToHelicopter,new Color(1,.7f,.25f));
            Marker(mesh,Map.StartPoint,new Color(.4f,.9f,1),3);if(Map.PackageAvailable)Marker(mesh,Map.PackagePoint,new Color(1,.83f,.25f),3.4f);var heli=Point(Map.HelicopterPoint);Line(mesh,heli-Vector2.right*4,heli+Vector2.right*4,2,new Color(.4f,1,.65f));Line(mesh,heli-Vector2.up*4,heli+Vector2.up*4,2,new Color(.4f,1,.65f));
            if(Map.Puzzle){Marker(mesh,Map.Puzzle.InteractionPoint,new Color(.75f,.55f,1),2.5f);if(Map.Puzzle.Unlocked && !Map.Puzzle.Reward.IsDelivered && !Map.Puzzle.Reward.IsDestroyed)Marker(mesh,Map.Puzzle.Reward.transform.position,new Color(.9f,.6f,1),2.7f);}foreach(var fragment in Map.VisibleFragmentPoints)Marker(mesh,fragment,new Color(1,.65f,.2f),2);Marker(mesh,Map.PlayerPoint,Color.white,2.3f);
        }
        void Marker(VertexHelper mesh,Vector3 position,Color color,float radius){var p=Point(position);Quad(mesh,p-new Vector2(radius,radius),p+new Vector2(radius,-radius),p+new Vector2(radius,radius),p+new Vector2(-radius,radius),color);}
        void DrawRoute(VertexHelper mesh,Vector3[] route,Color color){for(int i=1;i<route.Length;i++)Line(mesh,Point(route[i-1]),Point(route[i]),1.2f,color);}
        void Line(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color color){var delta=b-a;if(delta.sqrMagnitude<.001f)return;var n=new Vector2(-delta.y,delta.x).normalized*width*.5f;Quad(mesh,a-n,b-n,b+n,a+n,color);}
        void Quad(VertexHelper mesh,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color){int start=mesh.currentVertCount;foreach(var p in new[]{a,b,c,d}){var v=UIVertex.simpleVert;v.position=p;v.color=color;mesh.AddVert(v);}mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);}
    }
}
