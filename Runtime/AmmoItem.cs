using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// Ammunition (arrows, bolts, sling stones): goes in Ammo slots, in stacks. Equipment.ActiveAmmo is the stack to
    /// shoot; take one from it with Inventory.Remove for each shot. Picking more of it up tops the equipped stacks up
    /// first (with Equipped Items Leave The Bag). The package shoots nothing: your weapon code reads the ammo.
    /// </summary>
    [CreateAssetMenu(menuName = "Inventory/Ammo", fileName = "Ammo Item")]
    public class AmmoItem : ItemDefinition
    {
        [Header("Ammo")]
        [Tooltip("Optional. What your weapon code shoots for it (a projectile model).")]
        [SerializeField] GameObject projectile;

        public GameObject Projectile => projectile;

        void Reset()
        {
            maxStack = 20;
        }

        public override bool CanGoIn(EquipSlotType slot) => slot == EquipSlotType.Ammo;
    }
}
