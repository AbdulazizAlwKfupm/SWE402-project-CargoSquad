using CargoSquad.Cargo;
using CargoSquad.Maps;
using UnityEngine;
namespace CargoSquad.Bunker
{
    [DefaultExecutionOrder(-300)]
    public sealed class RoundCargoResources:MonoBehaviour
    {
        [SerializeField]SeededMapGenerator generator;
        [SerializeField]Vector2Int ammoRange=new Vector2Int(18,60),armorRange=new Vector2Int(15,50),healingRange=new Vector2Int(1,4);
        void Awake()
        {
            if(!generator || !generator.Generated)return;var random=new System.Random(generator.Plan.Seed^0x31C7);var category=(CargoResourceCategory)random.Next(1,4);var range=category==CargoResourceCategory.Heal?healingRange:category==CargoResourceCategory.Ammo?ammoRange:armorRange;
            int minimum=Mathf.Max(1,range.x),maximum=Mathf.Max(minimum,range.y);GetComponent<CargoItem>().ConfigureResource(category,random.Next(minimum,maximum+1));
        }
    }
}
