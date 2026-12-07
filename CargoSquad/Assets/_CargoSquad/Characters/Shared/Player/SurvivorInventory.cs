using System;
using CargoSquad.Bunker;
using UnityEngine;
using UnityEngine.InputSystem;
namespace CargoSquad.Player
{
    [DisallowMultipleComponent]
    public sealed class SurvivorInventory : MonoBehaviour
    {
        public Supplies Supplies {get;private set;}=new Supplies();
        public event Action Changed;
        public void RestoreState(Supplies data) {Supplies=new Supplies {ammo=data.ammo,armor=data.armor,healing=data.healing};Changed?.Invoke();}
        private void Update()
        {
            if(Time.timeScale<=0 || !GetComponent<PlayerController>().enabled)return;
            var key=Keyboard.current;var pad=Gamepad.current;
            if((key!=null && key.digit4Key.wasPressedThisFrame) || (pad!=null && pad.dpad.up.wasPressedThisFrame))Use(SupplyKind.Healing);
            if((key!=null && key.digit5Key.wasPressedThisFrame) || (pad!=null && pad.dpad.right.wasPressedThisFrame))Use(SupplyKind.Armor);
            if((key!=null && key.digit6Key.wasPressedThisFrame) || (pad!=null && pad.dpad.down.wasPressedThisFrame))Use(SupplyKind.Ammo);
        }
        public bool Add(SupplyKind kind,int amount)
        {
            if(amount<=0 || Time.timeScale<=0 || !GetComponent<PlayerController>().enabled || GetComponent<Combat.Health>().IsDead)return false;
            Supplies.Add(kind,amount);Changed?.Invoke();return true;
        }
        public bool CollectPickup(SupplyKind kind,int amount)
        {
            if(kind!=SupplyKind.Ammo)return Add(kind,amount);
            if(amount<=0 || Time.timeScale<=0 || !GetComponent<PlayerController>().enabled || GetComponent<Combat.Health>().IsDead)return false;
            GetComponent<Combat.PlayerWeapon>().AddReserve(amount);Changed?.Invoke();return true;
        }
        public Supplies DepositAll()
        {
            var result=Supplies;Supplies=new Supplies();Changed?.Invoke();return result;
        }
        public bool Use(SupplyKind kind)
        {
            var hp=GetComponent<Combat.Health>();if(!hp || hp.IsDead || Time.timeScale<=0)return false;
            if(kind==SupplyKind.Healing)
            {
                if(Supplies.healing<1 || hp.Current>=hp.Maximum)return false;
                Supplies.healing--;hp.Restore(25);
            }
            else if(kind==SupplyKind.Armor)
            {
                var armor=GetComponent<SurvivorArmor>();int amount=Mathf.Min(Supplies.armor,Mathf.FloorToInt(SurvivorArmor.Maximum-armor.Current));
                if(amount<=0)return false;Supplies.armor-=amount;armor.RestoreState(armor.Current+amount);
            }
            else
            {
                if(Supplies.ammo<1)return false;int amount=Mathf.Min(24,Supplies.ammo);Supplies.ammo-=amount;GetComponent<Combat.PlayerWeapon>().AddReserve(amount);
            }
            Changed?.Invoke();return true;
        }
    }
}
