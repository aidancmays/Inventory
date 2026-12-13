using System;

namespace InventorySystem
{
    /// <summary>
    /// What one particular item is like beyond its kind (roguelike style): blessed, cursed or neither, and whether
    /// its owner knows which yet. Lives on each ItemStack (and should go with an item wherever your game puts it, a
    /// pickup in the world for example). Ones in different states never stack together.
    ///
    /// Also how worn it is (wear), for items with a durability.
    ///
    /// The package only stores and saves it, and optionally makes cursed equipment stick (Equipment's Cursed Items
    /// Stick) and identifies items when equipped (Equipment's Equipping Identifies). What blessing and cursing do
    /// (damage, armour, worth) is your game's to decide.
    /// </summary>
    [Serializable]
    public struct ItemState : IEquatable<ItemState>
    {
        /// <summary>Above 0 = blessed (higher = more), below 0 = cursed, 0 = neither.</summary>
        public int blessing;

        /// <summary>Its owner doesn't know its blessing yet. False by default, so plain items are always known.</summary>
        public bool unidentified;

        /// <summary>
        /// How worn it is: uses taken off its ItemDefinition.Durability (0 = as new). It breaks when this reaches the
        /// durability (Inventory.Wear). Means nothing for items without a durability.
        /// </summary>
        public int wear;

        public ItemState(int blessing, bool unidentified = false, int wear = 0)
        {
            this.blessing = blessing;
            this.unidentified = unidentified;
            this.wear = wear < 0 ? 0 : wear;
        }

        /// <summary>Neither blessed nor cursed, and known.</summary>
        public static ItemState Normal => default;

        public bool IsBlessed => blessing > 0;
        public bool IsCursed => blessing < 0;
        public bool IsIdentified => !unidentified;

        /// <summary>The same, but known.</summary>
        public ItemState Identified() => new ItemState(blessing, false, wear);

        /// <summary>The same, worn this much more.</summary>
        public ItemState Worn(int more) => new ItemState(blessing, unidentified, wear + more);

        public bool Equals(ItemState other) => blessing == other.blessing && unidentified == other.unidentified && wear == other.wear;
        public override bool Equals(object obj) => obj is ItemState other && Equals(other);
        public override int GetHashCode() => (blessing * 2 + (unidentified ? 1 : 0)) * 397 ^ wear;
        public static bool operator ==(ItemState a, ItemState b) => a.Equals(b);
        public static bool operator !=(ItemState a, ItemState b) => !a.Equals(b);

        public override string ToString() =>
            (unidentified ? "unidentified " : "") + (blessing > 0 ? $"blessed +{blessing}" : blessing < 0 ? $"cursed {blessing}" : "normal") + (wear > 0 ? $", wear {wear}" : "");
    }
}
