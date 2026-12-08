using System;
using System.Collections.Generic;
using CargoSquad.Combat;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    public enum SpawnRole { Flanker, Armored, Ranged }
    [Serializable]
    public sealed class EnemySpawnEntry
    {
        public string name;
        public GameObject prefab;
        public SpawnRole role;
        [Min(0)] public float weight = 1;
        [Min(0)] public int maximumAlive = 3;
        [Min(.4f)] public float clearanceRadius = .65f;
        [Min(0)] public float unlockAfterSeconds;
    }
    /// <summary>Owns only spawned encounters. Reuses each enemy's existing AI, damage, animation and effects.</summary>
    [DisallowMultipleComponent]
    public sealed class EnemySpawnDirector : MonoBehaviour
    {
        [SerializeField] private BoxCollider ground;
        [SerializeField] private Transform survivor;
        [SerializeField] private CharacterSelection selection;
        [SerializeField] private CargoExtraction mission;
        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private EnemySpawnEntry[] enemies = Array.Empty<EnemySpawnEntry>();
        [Header("Round pacing")]
        [SerializeField, Min(.1f)] private float spawnInterval = 9f;
        [SerializeField, Min(0)] private float firstSpawnDelay = 3f;
        [SerializeField, Min(0)] private int maximumAlive = 6;
        [SerializeField, Min(0)] private int difficultyAliveCap = 12;
        [SerializeField, Min(0)] private float difficultyPerMinute = .2f;
        [Header("Placement")]
        [SerializeField, Min(2)] private float minimumPlayerDistance = 13f;
        [SerializeField, Min(2)] private float maximumPlayerDistance = 26f;
        [SerializeField, Min(0)] private float bunkerSafeRadius = 7f;
        [SerializeField] private Bounds bunkerExclusion;
        [SerializeField] private bool avoidCameraView = true;
        [Tooltip("Each spawn walks once toward a fixed point this far (at most) from where the survivor stood at spawn time. " +
                 "It is never updated; the monster must then detect the survivor with its own senses.")]
        [SerializeField, Min(0)] private float encounterAreaScatter = 4f;
        [SerializeField, Range(10,200)] private int placementAttempts = 90;
        [SerializeField, Min(0)] private float corpseLifetime = 6f;
        private sealed class Spawned { public Health health; public int entry; public float diedAt = -1; }
        private readonly List<Spawned> owned = new List<Spawned>();
        public event Action<Health> EnemySpawned;
        private Vector3 bunkerCenter;
        private bool started, ended;
        private float nextSpawn, roundStart;
        public int AliveCount { get { int n=0; foreach(var s in owned) if(s.health && !s.health.IsDead) n++; return n; } }
        public bool RoundEnded => ended;
        public GameObject[] ActiveEnemies { get { var list=new List<GameObject>(); foreach(var s in owned) if(s.health && !s.health.IsDead) list.Add(s.health.gameObject); return list.ToArray(); } }
        /// <summary>Read-only, non-allocating: fills <paramref name="results"/> with the living monsters this director spawned.</summary>
        public void GetActiveEnemies(List<Health> results) { results.Clear(); foreach(var s in owned) if(s.health && !s.health.IsDead) results.Add(s.health); }
        public EnemySpawnEntry[] Entries => enemies;
        private void Start()
        {
            bunkerCenter=survivor ? survivor.position : Vector3.zero;
            if(mission) mission.ResultFinalized += OnResult;
        }
        private void OnResult(MissionResult result) => EndRound();
        private void Update()
        {
            if(ended || !selection || !selection.HasStarted || Time.timeScale<=0) return;
            if(mission && mission.IsComplete) {EndRound();return;}
            if(!started) {started=true; roundStart=Time.time; nextSpawn=Time.time+firstSpawnDelay;}
            for(int i=owned.Count-1;i>=0;i--)
            {
                var item=owned[i];
                if(!item.health) {owned.RemoveAt(i);continue;}
                if(item.health.IsDead)
                {
                    if(item.diedAt<0) item.diedAt=Time.time;
                    if(Time.time-item.diedAt>=corpseLifetime) {Destroy(item.health.gameObject);owned.RemoveAt(i);}
                }
            }
            if(Time.time>=nextSpawn)
            {
                TrySpawnOne();
                nextSpawn=Time.time+Mathf.Max(1f,spawnInterval / Difficulty);
            }
        }
        private float Difficulty => 1f+Mathf.Max(0,Time.time-roundStart)/60f*difficultyPerMinute;
        public bool TrySpawnOne()
        {
            if(ended || !ground || !survivor || !selection || !selection.HasStarted || Time.timeScale<=0 || (mission && mission.IsComplete)) return false;
            var hp=survivor.GetComponent<Health>(); if(!hp || hp.IsDead) return false;
            int limit=Mathf.Min(difficultyAliveCap,Mathf.FloorToInt(maximumAlive*Difficulty));
            if(AliveCount>=limit) return false;
            float total=0;
            for(int i=0;i<enemies.Length;i++) if(Eligible(i)) total+=enemies[i].weight;
            if(total<=0) return false;
            float pick=UnityEngine.Random.value*total;
            for(int i=0;i<enemies.Length;i++)
            {
                if(!Eligible(i))continue; pick-=enemies[i].weight;
                if(pick>0)continue;
                if(!TryFindPosition(enemies[i],out var position)) return false;
                var instance=Instantiate(enemies[i].prefab,position,Quaternion.LookRotation((survivor.position-position).normalized),transform);
                instance.name=enemies[i].name+" Encounter";
                // One fixed, approximate destination from spawn-time information. No live tracking afterwards.
                var area=EncounterArea(position);
                var wolf=instance.GetComponent<MutatedWolfAI>(); if(wolf) wolf.ApproachEncounterArea(area);
                var armor=instance.GetComponent<ArmoredCreatureAI>(); if(armor) armor.ApproachEncounterArea(area);
                var spitter=instance.GetComponent<AcidSpitterAI>(); if(spitter) spitter.ApproachEncounterArea(area);
                var health=instance.GetComponent<Health>();owned.Add(new Spawned {health=health,entry=i});EnemySpawned?.Invoke(health); return true;
            }
            return false;
        }
        private bool Eligible(int index)
        {
            var entry=enemies[index]; if(!entry.prefab || entry.weight<=0 || (started && Time.time-roundStart<entry.unlockAfterSeconds)) return false;
            int n=0; foreach(var s in owned) if(s.entry==index && s.health && !s.health.IsDead)n++;
            return n<entry.maximumAlive;
        }
        public bool TryFindPosition(EnemySpawnEntry entry,out Vector3 position)
        {
            position=default; var bounds=ground.bounds; var path=new NavMeshPath();
            if(!NavMesh.SamplePosition(survivor.position,out var playerNav,3,NavMesh.AllAreas))return false;
            for(int attempt=0;attempt<placementAttempts;attempt++)
            {
                Vector2 offset=UnityEngine.Random.insideUnitCircle.normalized*UnityEngine.Random.Range(minimumPlayerDistance,maximumPlayerDistance);
                var candidate=new Vector3(survivor.position.x+offset.x,bounds.max.y,survivor.position.z+offset.y);
                if(candidate.x<bounds.min.x+1 || candidate.x>bounds.max.x-1 || candidate.z<bounds.min.z+1 || candidate.z>bounds.max.z-1)continue;
                if(!NavMesh.SamplePosition(candidate,out var sample,1f,NavMesh.AllAreas) || Mathf.Abs(sample.position.y-bounds.max.y)>.3f)continue;
                candidate=sample.position;
                if(Vector3.Distance(candidate,survivor.position)<minimumPlayerDistance || Vector3.Distance(candidate,bunkerCenter)<bunkerSafeRadius || bunkerExclusion.Contains(candidate))continue;
                if(avoidCameraView && gameplayCamera)
                {
                    var viewport=gameplayCamera.WorldToViewportPoint(candidate+Vector3.up);
                    if(viewport.z>0 && viewport.x>-.1f && viewport.x<1.1f && viewport.y>-.1f && viewport.y<1.1f)continue;
                }
                if(entry.role==SpawnRole.Flanker && Vector3.Dot((candidate-survivor.position).normalized,(selection.ActiveVisual ? selection.ActiveVisual.transform.forward : survivor.forward))>.65f)continue;
                if(!Clear(candidate,entry.clearanceRadius))continue;
                if(!NavMesh.CalculatePath(candidate,playerNav.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete)continue;
                bool wide=true;
                if(entry.role==SpawnRole.Armored)
                    for(int i=0;i<path.corners.Length-1;i++)
                        if(!Clear(path.corners[i],entry.clearanceRadius) || !Clear(Vector3.Lerp(path.corners[i],path.corners[i+1],.5f),entry.clearanceRadius)) {wide=false;break;}
                if(!wide)continue;
                // A spitter may start behind cover, but must have a path to a firing position.
                if(entry.role==SpawnRole.Ranged && Physics.Linecast(candidate+Vector3.up*1.4f,survivor.position,out var obstacle,~0,QueryTriggerInteraction.Ignore) && !obstacle.transform.IsChildOf(survivor))continue;
                position=candidate; return true;
            }
            return false;
        }
        /// <summary>A reachable navmesh point near where the survivor stood at spawn time, scattered so it is not exact.</summary>
        public Vector3 EncounterArea(Vector3 from)
        {
            var path=new NavMeshPath();
            for(int attempt=0;attempt<8;attempt++)
            {
                Vector2 offset=UnityEngine.Random.insideUnitCircle*encounterAreaScatter;
                var guess=survivor.position+new Vector3(offset.x,0,offset.y);
                if(NavMesh.SamplePosition(guess,out var hit,2f,NavMesh.AllAreas) &&
                   NavMesh.CalculatePath(from,hit.position,NavMesh.AllAreas,path) && path.status==NavMeshPathStatus.PathComplete)
                    return hit.position;
            }
            // Placement already proved a complete path to the survivor's spot.
            return NavMesh.SamplePosition(survivor.position,out var exact,3f,NavMesh.AllAreas)?exact.position:survivor.position;
        }
        private bool Clear(Vector3 point,float radius)
        {
            foreach(var hit in Physics.OverlapCapsule(point+Vector3.up*(radius+.08f),point+Vector3.up*1.7f,radius,~0,QueryTriggerInteraction.Ignore))
                if(hit!=ground && !hit.transform.IsChildOf(survivor)) return false;
            return true;
        }
        public void EndRound()
        {
            if(ended)return; ended=true;
            foreach(var item in owned) if(item.health) {item.health.gameObject.SetActive(false);Destroy(item.health.gameObject);}
            owned.Clear();
        }
        private void OnDestroy() {if(mission)mission.ResultFinalized-=OnResult;}
    }
}
