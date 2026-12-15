using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// Some number of one item, in one inventory bag: what a slot in a bag shows. Equipment points at stacks, so
    /// the weapon in a hand is a particular one (a particular upgrade, later) and not just "a longsword".
    /// Created and changed by Inventory only.
    /// </summary>
    public sealed class ItemStack
    {
        public ItemDefinition Item { get; }

        /// <summary>How many. 0 once the stack is gone from the inventory.</summary>
        public int Count { get; internal set; }

        /// <summary>The bag it is in. Null once gone from the inventory.</summary>
        public InventoryBag Bag { get; internal set; }

        /// <summary>
        /// Where it sits in a grid bag (InventoryBag.IsGrid): the top-left cell of what it covers, x across and y down
        /// from the top-left of the bag. Means nothing in other bags.
        /// </summary>
        public Vector2Int Cell { get; internal set; }

        /// <summary>Turned a quarter turn in a grid bag: it covers the item's GridSize with x and y swapped.</summary>
        public bool Rotated { get; internal set; }

        /// <summary>Cells across and down it covers in a grid bag (the item's GridSize, swapped when Rotated).</summary>
        public Vector2Int Size => InventoryBag.SizeOf(Item, Rotated);

        /// <summary>The cells it covers in a grid bag: <see cref="Cell"/> and <see cref="Size"/>.</summary>
        public RectInt Footprint => new RectInt(Cell, Size);

        /// <summary>Stays the same for the stack's life and across saves, so equipment can point at it.</summary>
        public string InstanceId { get; }

        /// <summary>
        /// What each one in the stack holds, for items with an amount (ItemDefinition.HasAmount): from 0 to MaxAmount,
        /// the same for every one in the stack (ones holding other amounts are separate stacks). 0 for other items.
        /// </summary>
        public float Amount { get; internal set; }

        /// <summary>
        /// Blessed, cursed or neither, and whether that is known yet (see <see cref="ItemState"/>). The same for every
        /// one in the stack: ones in another state are separate stacks. Change it with Inventory.SetState / Identify.
        /// </summary>
        public ItemState State { get; internal set; }

        /// <summary>Above 0 blessed, below 0 cursed (see <see cref="State"/>).</summary>
        public int Blessing => State.blessing;

        /// <summary>Its blessing is known (see <see cref="State"/>).</summary>
        public bool IsIdentified => State.IsIdentified;

        /// <summary>Uses left before it breaks (Item.Durability minus State.wear, at least 0). 0 for items that never break.</summary>
        public int Durability => Item.Breaks ? System.Math.Max(0, Item.Durability - State.wear) : 0;

        /// <summary>How much of its durability is left, 0 to 1 (1 for items that never break).</summary>
        public float DurabilityLeft => Item.Breaks ? (float)Durability / Item.Durability : 1f;

        /// <summary>Holds as much as it can (always true for items without an amount).</summary>
        public bool IsFull => !Item.HasAmount || Amount >= Item.MaxAmount - AmountTolerance;

        /// <summary>Amounts this close count as the same (for stacking).</summary>
        public const float AmountTolerance = 0.01f;

        /// <summary>Does another one of this item, holding this amount, belong in this stack?</summary>
        public bool Matches(ItemDefinition item, float amount) => Matches(item, amount, ItemState.Normal);

        /// <summary>Does another one of this item, holding this amount and in this state, belong in this stack?</summary>
        public bool Matches(ItemDefinition item, float amount, ItemState state) =>
            Item == item && State == state && (!item.HasAmount || System.Math.Abs(Amount - amount) <= AmountTolerance);

        /// <summary>How many more fit in this stack.</summary>
        public int Room => Item.StackLimit == int.MaxValue ? int.MaxValue : Item.StackLimit - Count;

        internal ItemStack(ItemDefinition item, int count, string instanceId, float amount = -1f, ItemState state = default)
        {
            State = state;
            Item = item;
            Count = count;
            Amount = item.HasAmount ? (amount < 0f ? item.MaxAmount : System.Math.Min(amount, item.MaxAmount)) : 0f;
            InstanceId = string.IsNullOrEmpty(instanceId) ? System.Guid.NewGuid().ToString("N") : instanceId;
        }

        public override string ToString()
        {
            string name = Item.HasAmount && !IsFull ? $"{Item.DisplayName} ({Amount:0.#}/{Item.MaxAmount:0.#})" : Item.DisplayName;
            return Count == 1 ? name : $"{name} x{Count}";
        }
    }
}
