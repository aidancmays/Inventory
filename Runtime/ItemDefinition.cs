using GameplayTags;
using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// One kind of item: what it is, not how many anyone has (that is an ItemStack in an Inventory).
    /// Shared asset. Plain items (keys, materials) use this class as it is; items that do something when equipped
    /// or used are subclasses (WeaponItem, ArmorItem, RingItem, SpellItem, ConsumableItem).
    ///
    /// Category is a gameplay tag and decides which inventory bag the item goes in: a bag takes the categories it
    /// lists and their descendants, so with Sword (parent Weapon) a Weapons bag takes swords.
    /// </summary>
    [CreateAssetMenu(menuName = "Inventory/Item", fileName = "Item")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("Used in save data. Set it once and never change it. Empty = the asset's name (so then never rename the asset).")]
        [SerializeField] string id;

        [SerializeField] string displayName;

        [TextArea]
        [SerializeField] string description;

        [Tooltip("Optional flavour text, shown apart from the description (lore, a line about the item). Empty = none.")]
        [TextArea]
        [SerializeField] string flavorText;

        [SerializeField] Sprite icon;

        [Tooltip("What kind of item this is (Weapon, Consumable, Key Item...). Decides which inventory bag it goes in.")]
        [SerializeField] GameplayTag category;

        [Tooltip("How many fit in one stack. 1 = each one is separate (weapons, armour). 0 = no limit.")]
        [Min(0)]
        [SerializeField] protected int maxStack = 1;

        [Tooltip("Each one holds an amount of something, up to this (a flask's fill, a lamp's oil). Only ones holding the same amount stack together. 0 = it holds no amount.")]
        [Min(0f)]
        [SerializeField] protected float maxAmount = 0f;

        [Tooltip("Cells it takes in a grid bag: X across, Y down (a knife 1 x 1, a sword 1 x 2, a great sword 1 x 3). " +
                 "Bags that aren't grids ignore it.")]
        [SerializeField] Vector2Int gridSize = Vector2Int.one;

        [Tooltip("Uses before it breaks (Inventory.Wear: what counts as a use is the game's to say, a hit landed or taken). " +
                 "0 = it never breaks.")]
        [Min(0)]
        [SerializeField] int durability;

        public string Id => string.IsNullOrEmpty(id) ? name : id;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public string Description => description;
        public string FlavorText => flavorText;
        public Sprite Icon => icon;
        public GameplayTag Category => category;

        /// <summary>Each one holds an amount, up to <see cref="MaxAmount"/> (see ItemStack.Amount).</summary>
        public bool HasAmount => maxAmount > 0f;

        /// <summary>Most each one holds. 0 for items without an amount.</summary>
        public float MaxAmount => maxAmount;

        /// <summary>
        /// Cells it takes in a grid bag (InventoryBag.IsGrid): x across, y down, each at least 1. Settable from code for
        /// items made at runtime and tests.
        /// </summary>
        public Vector2Int GridSize
        {
            get => new Vector2Int(Mathf.Max(1, gridSize.x), Mathf.Max(1, gridSize.y));
            set => gridSize = new Vector2Int(Mathf.Max(1, value.x), Mathf.Max(1, value.y));
        }

        /// <summary>Uses before it breaks (see Inventory.Wear). 0 = it never breaks. Settable from code (tests, runtime items).</summary>
        public int Durability
        {
            get => durability;
            set => durability = Mathf.Max(0, value);
        }

        /// <summary>It wears out and breaks (<see cref="Durability"/> above 0).</summary>
        public bool Breaks => durability > 0;

        /// <summary>More than one fits in a stack.</summary>
        public bool Stacks => maxStack != 1;

        /// <summary>How many fit in one stack (int.MaxValue for no limit).</summary>
        public int StackLimit => maxStack == 0 ? int.MaxValue : maxStack;

        /// <summary>Is the item's category that tag or a descendant of it? False with no category.</summary>
        public bool IsA(GameplayTag tag) => category != null && category.Is(tag);

        /// <summary>Can it be put in an equipment slot of that type? Plain items go nowhere.</summary>
        public virtual bool CanGoIn(EquipSlotType slot) => false;
    }
}
