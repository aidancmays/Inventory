using System;
using System.Collections.Generic;
using GameplayTags;
using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// One of a character's inventories: Consumables, Weapons, Armor, Key Items, a storage chest... Set up in the
    /// list on Inventory. Each takes the item categories it lists and is either unlimited or has a number of spaces;
    /// a stack takes one space however many it holds.
    ///
    /// What does not fit can go on to another bag (Overflow To), e.g. into a Storage bag like the bottomless box.
    /// Items in a Storage bag can't be equipped or used, and it only gets items that overflow or are moved into it.
    ///
    /// A grid bag (Grid on) is a Diablo-style grid of Columns x Rows cells instead: each stack takes its item's Grid
    /// Size there (a knife 1 x 1, a sword 1 x 2) at a cell of its own (ItemStack.Cell), and fits wherever those cells
    /// are free, upright or turned a quarter turn (ItemStack.Rotated). For a grid bag, an index (Reorder, UnequipInto,
    /// Inventory.IndexOf) is a cell, y * Columns + x, with <see cref="RotatedFlag"/> added to ask for it turned
    /// (see <see cref="IndexFor"/>).
    ///
    /// An Equipped bag holds what Equipment has equipped when its Equipped Items Leave The Bag is on (Equipment adds
    /// one if there is none). Items only get there by being equipped, and UI should not show it as a bag.
    /// </summary>
    [Serializable]
    public class InventoryBag
    {
        [Tooltip("Used in save data and by Overflow To. Set it once and never change it.")]
        [SerializeField] string id = "Bag";

        [SerializeField] string displayName;

        [Tooltip("Item categories this bag takes, with their descendants. Empty = every item. " +
                 "An item goes in the first bag in the list that takes it, so put specific bags above catch-alls.")]
        [SerializeField] List<GameplayTag> accepts = new List<GameplayTag>();

        [Tooltip("Off: the bag holds any number of stacks. On: it has Spaces spaces, one per stack.")]
        [SerializeField] bool limited;

        [Min(1)]
        [SerializeField] int spaces = 20;

        [Tooltip("On: the bag is a grid of Columns x Rows cells, and each stack takes as many cells as its item's Grid " +
                 "Size (Diablo-style). Limited and Spaces are not used.")]
        [SerializeField] bool grid;

        [Tooltip("Grid: cells across.")]
        [Min(1)]
        [SerializeField] int columns = 6;

        [Tooltip("Grid: cells down.")]
        [Min(1)]
        [SerializeField] int rows = 4;

        [Tooltip("A storage bag (chest, bottomless box): its items can't be equipped or used, and it only gets items that " +
                 "overflow into it or are moved into it.")]
        [SerializeField] bool storage;

        [Tooltip("Id of the bag that gets what does not fit here. Empty = what does not fit is refused.")]
        [SerializeField] string overflowTo;

        [Tooltip("Holds what Equipment has equipped, when its Equipped Items Leave The Bag is on. Items only get here by " +
                 "being equipped; pickups and moves never put anything here. Leave it unlimited.")]
        [SerializeField] bool equipped;

        [NonSerialized] List<ItemStack> stacks;

        public string Id => id;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? id : displayName;
        public bool Limited => limited || grid;

        /// <summary>
        /// How many stacks fit (int.MaxValue when unlimited). For a grid bag, how many cells it has (Columns x Rows).
        /// </summary>
        public int Spaces => grid ? Columns * Rows : limited ? Mathf.Max(1, spaces) : int.MaxValue;

        /// <summary>A Diablo-style grid: stacks take their item's GridSize in cells (see ItemStack.Cell).</summary>
        public bool IsGrid => grid;

        /// <summary>Cells across (0 when not a grid).</summary>
        public int Columns => grid ? Mathf.Max(1, columns) : 0;

        /// <summary>Cells down (0 when not a grid).</summary>
        public int Rows => grid ? Mathf.Max(1, rows) : 0;

        public bool IsStorage => storage;
        public string OverflowTo => overflowTo;

        /// <summary>The bag equipped items are kept in (see Equipment.EquippedItemsLeaveTheBag). Not a bag to show.</summary>
        public bool HoldsEquipped
        {
            get => equipped;
            internal set => equipped = value;
        }

        public IReadOnlyList<ItemStack> Stacks => List;
        /// <summary>Stacks in the bag; for a grid bag, cells covered.</summary>
        public int UsedSpaces => grid ? CoveredCells() : List.Count;

        /// <summary>Free spaces; for a grid bag, free cells (which says nothing about whether a big item fits: see HasRoomForNew).</summary>
        public int FreeSpaces => grid ? Mathf.Max(0, Spaces - CoveredCells()) : limited ? Mathf.Max(0, Spaces - List.Count) : int.MaxValue;
        public bool IsFull => FreeSpaces == 0;

        internal List<ItemStack> List => stacks ??= new List<ItemStack>();

        public InventoryBag() { }

        public InventoryBag(string id, bool limited = false, int spaces = 20, params GameplayTag[] accepts)
        {
            this.id = id;
            this.limited = limited;
            this.spaces = spaces;
            this.accepts = new List<GameplayTag>(accepts);
        }

        /// <summary>A grid bag of columns x rows cells.</summary>
        public static InventoryBag Grid(string id, int columns, int rows, params GameplayTag[] accepts) =>
            new InventoryBag(id, true, 1, accepts) { grid = true, columns = Mathf.Max(1, columns), rows = Mathf.Max(1, rows) };

        /// <summary>Is this the kind of item this bag holds? (Says nothing about room.)</summary>
        public bool Accepts(ItemDefinition item)
        {
            if (item == null) return false;
            if (accepts.Count == 0) return true;

            foreach (GameplayTag tag in accepts)
            {
                if (item.IsA(tag)) return true;
            }

            return false;
        }

        /// <summary>
        /// How many more of the item fit, in its stacks here and in free spaces (clamped to int.MaxValue).
        /// 0 for an item the bag does not take, except in storage, which takes anything sent to it.
        /// </summary>
        public int RoomFor(ItemDefinition item, float amount = -1f) => RoomFor(item, amount, ItemState.Normal);

        /// <summary>The same, for ones in a state (blessed, cursed, unidentified): only stacks in that state take them.</summary>
        public int RoomFor(ItemDefinition item, float amount, ItemState state)
        {
            if (item == null || (!storage && !Accepts(item))) return 0;

            long room = 0;
            if (item.Stacks)
            {
                float each = Inventory.AmountOf(item, amount);
                foreach (ItemStack stack in List)
                {
                    if (stack.Matches(item, each, state)) room += stack.Room;
                }
            }

            long spacesFree = grid ? FreeFootprints(item) : Math.Min(FreeSpaces, int.MaxValue);
            room += spacesFree * item.StackLimit;
            return (int)Math.Min(room, int.MaxValue);
        }

        /// <summary>
        /// Is there a place for a new stack of the item: a free space, or in a grid bag, free cells its size fits in?
        /// </summary>
        public bool HasRoomForNew(ItemDefinition item) => grid ? TryFindPlace(item, out _, out _) : !IsFull;

        // ---- Grid ----

        /// <summary>Added to a cell index (OR) to ask for the item turned a quarter turn there.</summary>
        public const int RotatedFlag = 1 << 30;

        /// <summary>The index asking for a cell, upright or turned.</summary>
        public int IndexFor(Vector2Int cell, bool rotated) => IndexOfCell(cell) | (rotated ? RotatedFlag : 0);

        /// <summary>Is the turned flag on the index?</summary>
        public static bool IsRotatedIndex(int index) => index >= 0 && (index & RotatedFlag) != 0;

        /// <summary>The index without the turned flag.</summary>
        public static int CellIndexOf(int index) => index >= 0 ? index & ~RotatedFlag : index;

        /// <summary>Cells an item covers, upright or turned a quarter turn.</summary>
        public static Vector2Int SizeOf(ItemDefinition item, bool rotated)
        {
            Vector2Int size = item.GridSize;
            return rotated ? new Vector2Int(size.y, size.x) : size;
        }

        /// <summary>The cell for an index (index = y * Columns + x; the turned flag is ignored).</summary>
        public Vector2Int CellAt(int index)
        {
            index = CellIndexOf(index);
            int across = Mathf.Max(1, Columns);
            return new Vector2Int(index % across, index / across);
        }

        /// <summary>The index of a cell (y * Columns + x).</summary>
        public int IndexOfCell(Vector2Int cell) => cell.y * Columns + cell.x;

        /// <summary>Is the index a cell of this grid?</summary>
        public bool IsCellIndex(int index) => grid && index >= 0 && CellIndexOf(index) < Spaces;

        /// <summary>Is the area inside the grid?</summary>
        public bool InBounds(RectInt area) =>
            grid && area.xMin >= 0 && area.yMin >= 0 && area.xMax <= Columns && area.yMax <= Rows;

        /// <summary>
        /// Would one of the item fit with its top-left at that cell: inside the grid, covering no stack but the ones
        /// to ignore (the stack being moved, one that will be moved out of the way)? False for bags that aren't grids.
        /// </summary>
        public bool Fits(ItemDefinition item, Vector2Int cell, ItemStack ignore = null, ItemStack alsoIgnore = null) =>
            item != null && Fits(item.GridSize, cell, ignore, alsoIgnore);

        /// <summary>Would something covering size cells fit with its top-left at that cell (see the item version)?</summary>
        public bool Fits(Vector2Int size, Vector2Int cell, ItemStack ignore = null, ItemStack alsoIgnore = null)
        {
            if (!grid) return false;
            var area = new RectInt(cell, size);
            if (!InBounds(area)) return false;

            foreach (ItemStack stack in List)
            {
                if (stack != ignore && stack != alsoIgnore && stack.Footprint.Overlaps(area)) return false;
            }
            return true;
        }

        /// <summary>
        /// The first cell one of the item fits at, looking down each column from the left (as Diablo fills a bag).
        /// False when it fits nowhere, or the bag isn't a grid.
        /// </summary>
        public bool TryFindCell(ItemDefinition item, out Vector2Int cell, ItemStack ignore = null)
        {
            cell = default;
            return grid && item != null && TryFindCell(item.GridSize, out cell, ignore);
        }

        /// <summary>The first cell something covering size cells fits at, looking down each column from the left.</summary>
        public bool TryFindCell(Vector2Int size, out Vector2Int cell, ItemStack ignore = null)
        {
            cell = default;
            if (!grid) return false;

            for (int x = 0; x + size.x <= Columns; x++)
            {
                for (int y = 0; y + size.y <= Rows; y++)
                {
                    var at = new Vector2Int(x, y);
                    if (!Fits(size, at, ignore)) continue;
                    cell = at;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Where one of the item goes when put in without asking for a place: the first cell it fits upright, else the
        /// first it fits turned a quarter turn. False when it fits neither way.
        /// </summary>
        public bool TryFindPlace(ItemDefinition item, out Vector2Int cell, out bool rotated, ItemStack ignore = null)
        {
            rotated = false;
            cell = default;
            if (!grid || item == null) return false;
            if (TryFindCell(item.GridSize, out cell, ignore)) return true;

            Vector2Int turned = SizeOf(item, true);
            if (turned == item.GridSize || !TryFindCell(turned, out cell, ignore)) return false;
            rotated = true;
            return true;
        }

        /// <summary>The stack covering a cell, or null.</summary>
        public ItemStack StackAt(Vector2Int cell)
        {
            if (!grid) return null;
            foreach (ItemStack stack in List)
            {
                if (stack.Footprint.Contains(cell)) return stack;
            }
            return null;
        }

        /// <summary>Adds the stacks covering any of the area (but the one to ignore) to results.</summary>
        public void StacksUnder(RectInt area, List<ItemStack> results, ItemStack ignore = null)
        {
            if (!grid) return;
            foreach (ItemStack stack in List)
            {
                if (stack != ignore && stack.Footprint.Overlaps(area)) results.Add(stack);
            }
        }

        bool[] Covered(out int across)
        {
            across = Columns;
            var covered = new bool[Columns * Rows];
            foreach (ItemStack stack in List)
            {
                RectInt area = stack.Footprint;
                for (int x = Mathf.Max(0, area.xMin); x < Mathf.Min(Columns, area.xMax); x++)
                {
                    for (int y = Mathf.Max(0, area.yMin); y < Mathf.Min(Rows, area.yMax); y++) covered[y * across + x] = true;
                }
            }
            return covered;
        }

        int CoveredCells()
        {
            int count = 0;
            foreach (bool on in Covered(out _))
            {
                if (on) count++;
            }
            return count;
        }

        /// <summary>
        /// How many more of the item fit, placed one after another where each first fits upright, then where each
        /// first fits turned (as Add places them).
        /// </summary>
        int FreeFootprints(ItemDefinition item)
        {
            bool[] covered = Covered(out int across);
            int count = Fill(covered, across, item.GridSize);
            Vector2Int turned = SizeOf(item, true);
            if (turned != item.GridSize) count += Fill(covered, across, turned);
            return count;
        }

        int Fill(bool[] covered, int across, Vector2Int size)
        {
            int count = 0;
            for (int x = 0; x + size.x <= Columns; x++)
            {
                for (int y = 0; y + size.y <= Rows; y++)
                {
                    if (!Free(covered, across, x, y, size)) continue;
                    for (int dx = 0; dx < size.x; dx++)
                    {
                        for (int dy = 0; dy < size.y; dy++) covered[(y + dy) * across + x + dx] = true;
                    }
                    count++;
                }
            }
            return count;
        }

        static bool Free(bool[] covered, int across, int x, int y, Vector2Int size)
        {
            for (int dx = 0; dx < size.x; dx++)
            {
                for (int dy = 0; dy < size.y; dy++)
                {
                    if (covered[(y + dy) * across + x + dx]) return false;
                }
            }
            return true;
        }

        /// <summary>How many of the item are in this bag.</summary>
        public int Count(ItemDefinition item)
        {
            int count = 0;
            foreach (ItemStack stack in List)
            {
                if (stack.Item == item) count += stack.Count;
            }
            return count;
        }
    }
}
