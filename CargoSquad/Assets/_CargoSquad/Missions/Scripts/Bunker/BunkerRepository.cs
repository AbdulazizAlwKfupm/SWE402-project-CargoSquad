using System;
using System.Collections.Generic;
using System.IO;
using CargoSquad.Player;
using UnityEngine;
namespace CargoSquad.Bunker
{
    public enum SupplyKind { Ammo, Armor, Healing }
    [Serializable] public sealed class Supplies
    {
        public int ammo,armor,healing;
        public int Get(SupplyKind kind)=>kind==SupplyKind.Ammo?ammo:kind==SupplyKind.Armor?armor:healing;
        public void Add(SupplyKind kind,int amount) {if(kind==SupplyKind.Ammo)ammo=Mathf.Max(0,ammo+amount);else if(kind==SupplyKind.Armor)armor=Mathf.Max(0,armor+amount);else healing=Mathf.Max(0,healing+amount);}
    }
    [Serializable] public sealed class SurvivorRecord
    {
        public string id;
        public float health,armor;
        public int magazine,reserve;
        public Supplies storage=new Supplies(),carried=new Supplies();
    }
    [Serializable] public sealed class BunkerSave
    {
        public int version=2;
        public Supplies storage=new Supplies();
        public List<SurvivorRecord> survivors=new List<SurvivorRecord>();
        public List<string> rewards=new List<string>();
    }
    /// <summary>Atomic survivor profiles and a shared bunker bank. Version 1 private stores migrate once without losing supplies.</summary>
    public sealed class BunkerRepository
    {
        public static string FilePathOverride;
        public static string DefaultPath=>FilePathOverride ?? Path.Combine(Application.persistentDataPath,"CargoSquad-survivors-v1.json");
        private readonly string path;
        public BunkerSave Data {get;private set;}
        public BunkerRepository(string filePath=null)
        {
            path=filePath??DefaultPath; Data=Load(path)??Load(path+".backup")??new BunkerSave();
            if(Data.version==1)
            {
                foreach(var record in Data.survivors){foreach(SupplyKind kind in Enum.GetValues(typeof(SupplyKind)))Data.storage.Add(kind,record.storage.Get(kind));record.storage=new Supplies();}
                Data.version=2;Save();
            }
        }
        static BunkerSave Load(string path)
        {
            if(!File.Exists(path))return null;
            try
            {
                var data=JsonUtility.FromJson<BunkerSave>(File.ReadAllText(path));
                if(data==null || (data.version!=1 && data.version!=2) || data.survivors==null || data.rewards==null)return null;
                data.storage??=new Supplies();foreach(SupplyKind kind in Enum.GetValues(typeof(SupplyKind)))data.storage.Add(kind,0);
                foreach(var record in data.survivors)
                {
                    if(record==null || string.IsNullOrEmpty(record.id) || !float.IsFinite(record.health) || !float.IsFinite(record.armor))return null;
                    record.storage??=new Supplies();record.carried??=new Supplies();record.health=Mathf.Max(0,record.health);record.armor=Mathf.Clamp(record.armor,0,100);
                    record.magazine=Mathf.Max(0,record.magazine);record.reserve=Mathf.Max(0,record.reserve);
                    foreach(SupplyKind kind in Enum.GetValues(typeof(SupplyKind))) {record.storage.Add(kind,0);record.carried.Add(kind,0);}
                }
                return data;
            }
            catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException) {Debug.LogWarning("Bunker save unavailable: "+e.Message);return null;}
        }
        public SurvivorRecord Get(SurvivorKind kind,float maximum,int magazine,int reserve)
        {
            string id=kind.ToString();var record=Data.survivors.Find(s=>s.id==id);
            if(record==null) {record=new SurvivorRecord {id=id,health=maximum,magazine=magazine,reserve=reserve};Data.survivors.Add(record);}
            record.health=Mathf.Min(record.health,maximum);return record;
        }
        public void ResetSurvivorProfile(SurvivorRecord record,float maximum,int magazine,int reserve)
        {
            record.health=Mathf.Max(1,maximum);record.armor=0;record.magazine=Mathf.Max(0,magazine);record.reserve=Mathf.Max(0,reserve);
            record.storage=new Supplies();record.carried=new Supplies();Save();
        }
        /// <summary>Full new game: the exact state a first launch creates (no file). Survivor records are recreated lazily by Get.
        /// The second atomic save also replaces the rollback copy, so a stale backup can never restore old progress.</summary>
        public void ResetAllProgress()
        {
            Data=new BunkerSave();Save();Save();
        }
        public bool Credit(SurvivorRecord record,string rewardId,SupplyKind kind,int amount)
        {
            if(amount<=0 || string.IsNullOrEmpty(rewardId) || Data.rewards.Contains(rewardId))return false;
            record.storage.Add(kind,amount);Data.rewards.Add(rewardId);Save();return true;
        }
        public Supplies SharedStorage=>Data.storage;
        public bool CreditShared(string rewardId,SupplyKind kind,int amount)
        {
            if(amount<=0 || string.IsNullOrEmpty(rewardId) || Data.rewards.Contains(rewardId))return false;
            Data.storage.Add(kind,amount);Data.rewards.Add(rewardId);Save();return true;
        }
        public bool Withdraw(SurvivorRecord record,SupplyKind kind,int amount,bool shared=false)
        {
            var stock=shared?Data.storage:record.storage;if(amount<=0 || stock.Get(kind)<amount)return false;
            stock.Add(kind,-amount);record.carried.Add(kind,amount);Save();return true;
        }
        public bool Heal(SurvivorRecord record,float maximum,bool shared=false)
        {
            var stock=shared?Data.storage:record.storage;if(record.health>=maximum || stock.healing<1)return false;
            stock.healing--;record.health=Mathf.Min(maximum,record.health+25);Save();return true;
        }
        public bool EquipArmor(SurvivorRecord record,bool shared=false)
        {
            var stock=shared?Data.storage:record.storage;int amount=Mathf.Min(25,Mathf.FloorToInt(100-record.armor),stock.armor);
            if(amount<=0)return false;
            stock.armor-=amount;record.armor+=amount;Save();return true;
        }
        public bool RefillAmmo(SurvivorRecord record,int magazineSize,int desiredReserve,bool shared=false)
        {
            var stock=shared?Data.storage:record.storage;int amount=Mathf.Min(stock.ammo,Mathf.Max(0,magazineSize-record.magazine)+Mathf.Max(0,desiredReserve-record.reserve));
            if(amount<=0)return false;
            stock.ammo-=amount;int loaded=Mathf.Min(amount,Mathf.Max(0,magazineSize-record.magazine));record.magazine+=loaded;record.reserve+=amount-loaded;Save();return true;
        }
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string pending=path+".pending";File.WriteAllText(pending,JsonUtility.ToJson(Data,true));
            if(File.Exists(path))File.Replace(pending,path,path+".backup");else File.Move(pending,path);
        }
    }
}
