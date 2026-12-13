using System;
using System.Collections.Generic;

namespace InventorySystem
{
    /// <summary>What an Inventory needs saved: every stack, by bag id and item id. Plain data, ready for JsonUtility.</summary>
    [Serializable]
    public class InventorySnapshot
    {
        [Serializable]
        public struct Stack
        {
            public string bag;
            public string item;
            public int count;
            public string instance;
            /// <summary>What each one holds, for items with an amount (negative = full).</summary>
            public float amount;
            /// <summary>Where it sat in a grid bag (top-left cell), when <see cref="placed"/>.</summary>
            public int x, y;
            /// <summary>
            /// It was in a grid bag and x, y say where. False in saves from before grids (and for other bags): it is put
            /// wherever it fits.
            /// </summary>
            public bool placed;
            /// <summary>Turned a quarter turn in its grid bag.</summary>
            public bool rotated;
            /// <summary>ItemState.blessing: above 0 blessed, below 0 cursed (0 in saves from before states).</summary>
            public int blessing;
            /// <summary>ItemState.unidentified (false in saves from before states: known).</summary>
            public bool unidentified;
            /// <summary>ItemState.wear: uses taken off its durability (0 in saves from before durability: as new).</summary>
            public int wear;
        }

        public List<Stack> stacks = new List<Stack>();
    }

    /// <summary>
    /// What Equipment needs saved: which stack (by instance id) is in which slot, and what is selected.
    /// Restore the inventory first. Modifiers and abilities are not saved: equipping applies them again.
    /// </summary>
    [Serializable]
    public class EquipmentSnapshot
    {
        [Serializable]
        public struct Slot
        {
            public EquipSlotType type;
            public int index;
            public string instance;
        }

        [Serializable]
        public struct Selection
        {
            public EquipSlotType type;
            public int index;
        }

        public List<Slot> slots = new List<Slot>();
        public List<Selection> selected = new List<Selection>();
    }
}
