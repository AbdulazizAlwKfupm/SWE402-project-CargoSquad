#if UNITY_EDITOR
using System;
using System.IO;
using CargoSquad.Bunker;
using CargoSquad.Player;
using NUnit.Framework;
namespace CargoSquad.Tests
{
    public sealed class BunkerRepositoryTests
    {
        string path;
        [SetUp]public void Setup()=>path=Path.Combine(Path.GetTempPath(),"CargoSquad-bank-"+Guid.NewGuid()+".json");
        [Test]public void SurvivorStocksDamageAndAmmunitionSurviveReloadIndependently()
        {
            var bank=new BunkerRepository(path);
            foreach(SurvivorKind kind in Enum.GetValues(typeof(SurvivorKind)))
            {
                var record=bank.Get(kind,100,10,40);record.health=25+(int)kind;record.magazine=2+(int)kind;record.armor=10*(int)kind;
                bank.Credit(record,"crate-"+kind,SupplyKind.Ammo,48);
            }
            bank.Save();bank=new BunkerRepository(path);
            foreach(SurvivorKind kind in Enum.GetValues(typeof(SurvivorKind)))
            {
                var record=bank.Get(kind,100,10,40);Assert.That(record.health,Is.EqualTo(25+(int)kind));Assert.That(record.magazine,Is.EqualTo(2+(int)kind));Assert.That(record.storage.ammo,Is.EqualTo(48));
            }
        }
        [Test]public void ExtractionRewardsCannotDuplicateAndServicesConsumeOnlySelectedStock()
        {
            var bank=new BunkerRepository(path);var medic=bank.Get(SurvivorKind.Medic,100,8,32);var heavy=bank.Get(SurvivorKind.Heavy,130,5,20);
            medic.health=50;medic.magazine=2;medic.reserve=0;
            Assert.That(bank.Credit(medic,"round:crate",SupplyKind.Healing,2),Is.True);Assert.That(bank.Credit(medic,"round:crate",SupplyKind.Healing,2),Is.False);
            bank=new BunkerRepository(path);medic=bank.Get(SurvivorKind.Medic,100,8,32);
            Assert.That(bank.Credit(medic,"round:crate",SupplyKind.Healing,2),Is.False);Assert.That(bank.Heal(medic,100),Is.True);Assert.That(medic.health,Is.EqualTo(75));Assert.That(medic.storage.healing,Is.EqualTo(1));
            Assert.That(bank.Withdraw(medic,SupplyKind.Healing,1),Is.True);Assert.That(medic.carried.healing,Is.EqualTo(1));Assert.That(bank.Withdraw(medic,SupplyKind.Healing,1),Is.False);
            bank.Credit(medic,"armor",SupplyKind.Armor,25);Assert.That(bank.EquipArmor(medic),Is.True);Assert.That(medic.armor,Is.EqualTo(25));Assert.That(medic.storage.armor,Is.Zero);
            bank.Credit(medic,"ammo",SupplyKind.Ammo,24);Assert.That(bank.RefillAmmo(medic,8,32),Is.True);Assert.That(medic.magazine,Is.EqualTo(8));Assert.That(medic.reserve,Is.EqualTo(18));Assert.That(medic.storage.ammo,Is.Zero);
            Assert.That(heavy.health,Is.EqualTo(130));Assert.That(heavy.storage.ammo,Is.Zero);
        }
        [Test]public void ResetRestoresOnlyOneProfileAndKeepsRewardLedger()
        {
            var bank=new BunkerRepository(path);var heavy=bank.Get(SurvivorKind.Heavy,130,5,20);var medic=bank.Get(SurvivorKind.Medic,100,4,12);heavy.health=0;heavy.armor=50;heavy.carried.healing=2;bank.Credit(heavy,"credited",SupplyKind.Ammo,24);medic.health=31;medic.storage.armor=25;
            bank.ResetSurvivorProfile(heavy,130,5,20);bank=new BunkerRepository(path);heavy=bank.Get(SurvivorKind.Heavy,130,5,20);medic=bank.Get(SurvivorKind.Medic,100,4,12);
            Assert.That(heavy.health,Is.EqualTo(130));Assert.That(heavy.armor+heavy.carried.healing+heavy.storage.ammo,Is.Zero);Assert.That(heavy.magazine,Is.EqualTo(5));Assert.That(heavy.reserve,Is.EqualTo(20));Assert.That(medic.health,Is.EqualTo(31));Assert.That(medic.storage.armor,Is.EqualTo(25));Assert.That(bank.Credit(heavy,"credited",SupplyKind.Ammo,24),Is.False);
        }
        [Test]public void OldPrivateStoresMigrateOnceIntoSharedDrawersWithoutLoss()
        {
            File.WriteAllText(path,"{\"version\":1,\"survivors\":[{\"id\":\"Heavy\",\"health\":62,\"armor\":5,\"magazine\":2,\"reserve\":3,\"storage\":{\"ammo\":20,\"armor\":17,\"healing\":2},\"carried\":{\"healing\":1}},{\"id\":\"Medic\",\"health\":31,\"storage\":{\"ammo\":10,\"healing\":1}}],\"rewards\":[\"old-credit\"]}");
            var bank=new BunkerRepository(path);Assert.That(bank.Data.version,Is.EqualTo(2));Assert.That(bank.SharedStorage.ammo,Is.EqualTo(30));Assert.That(bank.SharedStorage.armor,Is.EqualTo(17));Assert.That(bank.SharedStorage.healing,Is.EqualTo(3));Assert.That(bank.Get(SurvivorKind.Heavy,130,5,20).health,Is.EqualTo(62));Assert.That(bank.Get(SurvivorKind.Heavy,130,5,20).carried.healing,Is.EqualTo(1));Assert.That(bank.Data.survivors.TrueForAll(r=>r.storage.ammo+r.storage.armor+r.storage.healing==0),Is.True);
            bank=new BunkerRepository(path);Assert.That(bank.SharedStorage.ammo,Is.EqualTo(30));Assert.That(bank.CreditShared("old-credit",SupplyKind.Ammo,50),Is.False);
        }
        [Test]public void SharedLootCanEquipDifferentSurvivorsWithoutDuplicatingOrResettingTheBank()
        {
            var bank=new BunkerRepository(path);var heavy=bank.Get(SurvivorKind.Heavy,130,0,0);var medic=bank.Get(SurvivorKind.Medic,100,0,0);medic.health=50;
            bank.CreditShared("ammo",SupplyKind.Ammo,40);bank.CreditShared("armor",SupplyKind.Armor,17);bank.CreditShared("heal",SupplyKind.Healing,2);
            Assert.That(bank.RefillAmmo(medic,4,12,true),Is.True);Assert.That(medic.magazine,Is.EqualTo(4));Assert.That(medic.reserve,Is.EqualTo(12));Assert.That(bank.Withdraw(heavy,SupplyKind.Ammo,24,true),Is.True);Assert.That(heavy.carried.ammo,Is.EqualTo(24));Assert.That(bank.Heal(medic,100,true),Is.True);Assert.That(medic.health,Is.EqualTo(75));Assert.That(bank.EquipArmor(heavy,true),Is.True);Assert.That(heavy.armor,Is.EqualTo(17));
            bank.ResetSurvivorProfile(heavy,130,5,20);bank=new BunkerRepository(path);Assert.That(bank.SharedStorage.healing,Is.EqualTo(1));Assert.That(bank.SharedStorage.ammo+bank.SharedStorage.armor,Is.Zero);Assert.That(bank.CreditShared("ammo",SupplyKind.Ammo,40),Is.False);
        }
        [Test]public void CorruptLatestSaveUsesLastCompleteBackup()
        {
            var bank=new BunkerRepository(path);var record=bank.Get(SurvivorKind.Scout,85,8,32);record.health=32;bank.Save();bank.Save();File.WriteAllText(path,"broken");
            Assert.That(new BunkerRepository(path).Get(SurvivorKind.Scout,85,8,32).health,Is.EqualTo(32));
        }
    }
}
#endif
