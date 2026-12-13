using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// Everything a character carries, split into bags by item type (see InventoryBag): each bag unlimited or with
    /// a number of spaces. Put it on the character root; Equipment uses it.
    ///
    /// Adding an item puts it in the first bag that takes it (and isn't storage): first into stacks of it already
    /// there, then into free spaces; what still does not fit follows the bag's Overflow To. Add returns how many went in.
    ///
    /// Grid bags (InventoryBag.IsGrid) place each new stack at the first cells its item's GridSize fits in; Place (or
    /// Reorder with a cell index) moves a stack to a cell, merging into or swapping with one stack in the way.
    /// </summary>
    [DefaultExecutionOrder(-90)] // after StatSheet and TagHolder, before Equipment and anything that reads the contents
    [DisallowMultipleComponent]
    public class Inventory : MonoBehaviour
    {
        [Serializable]
        public struct ItemAmount
        {
            public ItemDefinition item;
            [Min(1)] public int count;
        }

        [Tooltip("The bags, in the order items look for a home: put specific bags above catch-alls.")]
        [SerializeField] List<InventoryBag> bags = new List<InventoryBag>
        {
            new InventoryBag("Items"),
        };

        [Tooltip("Carried at the start.")]
        [SerializeField] List<ItemAmount> startingItems = new List<ItemAmount>();

        [Tooltip("Every item in the game, so saved items can be found again by id. Only needed for Restore.")]
        [SerializeField] ItemDatabase database;

        /// <summary>
        /// (stack, its previous count). Raised when a stack is created (previous 0), grows, shrinks, is emptied
        /// (Count 0, Bag null), is moved to another bag (Count unchanged; read Bag) or to another place in its bag
        /// (Count unchanged; see Reorder).
        /// </summary>
        public event Action<ItemStack, int> StackChanged;

        /// <summary>An item wore out (<see cref="Wear"/>) and is gone. Raised where Wear was called (the server).</summary>
        public event Action<ItemDefinition> Broke;

        public IReadOnlyList<InventoryBag> Bags => bags;
        /// <summary>Every item in the game, for Restore (and debug panels). Set it here or in the inspector.</summary>
        public ItemDatabase Database
        {
            get => database;
            set => database = value;
        }

        void Awake()
        {
            foreach (ItemAmount entry in startingItems)
            {
                if (entry.item == null) continue;

                int added = Add(entry.item, Mathf.Max(1, entry.count));
                if (added < entry.count) Debug.LogWarning($"{name}: only {added} of {entry.count} starting '{entry.item.DisplayName}' fit.", this);
            }
        }

        void OnValidate()
        {
            var ids = new HashSet<string>();
            foreach (InventoryBag bag in bags)
            {
                if (bag != null && !ids.Add(bag.Id)) Debug.LogWarning($"{name}: two inventory bags have the id '{bag.Id}'.", this);
            }
        }

        // ---- Finding ----

        public InventoryBag GetBag(string id)
        {
            foreach (InventoryBag bag in bags)
            {
                if (bag.Id == id) return bag;
            }
            return null;
        }

        /// <summary>
        /// The bag an item goes in when picked up: the first bag that takes it and is neither storage nor the Equipped
        /// bag. Null if none does.
        /// </summary>
        public InventoryBag HomeOf(ItemDefinition item)
        {
            foreach (InventoryBag bag in bags)
            {
                if (!bag.IsStorage && !bag.HoldsEquipped && bag.Accepts(item)) return bag;
            }
            return null;
        }

        /// <summary>
        /// The bag that holds equipped items (see Equipment.EquippedItemsLeaveTheBag), or null when equipped items
        /// stay in their bags.
        /// </summary>
        public InventoryBag EquippedBag
        {
            get
            {
                foreach (InventoryBag bag in bags)
                {
                    if (bag.HoldsEquipped) return bag;
                }
                return null;
            }
        }

        /// <summary>
        /// The first bag on the item's way in (its home, then overflow) with a free space (in a grid bag, free cells
        /// the item's size fits in). Null if none.
        /// </summary>
        public InventoryBag BagWithRoomFor(ItemDefinition item)
        {
            var visited = new HashSet<InventoryBag>();
            for (InventoryBag bag = HomeOf(item); bag != null && visited.Add(bag); bag = NextOverflow(bag, item))
            {
                if (bag.HasRoomForNew(item)) return bag;
            }
            return null;
        }

        /// <summary>
        /// Where a stack is in its bag (-1 if it is in none of this inventory's bags). In a grid bag, the index of its
        /// top-left cell (y * Columns + x), with InventoryBag.RotatedFlag when it is turned.
        /// </summary>
        public int IndexOf(ItemStack stack)
        {
            if (!Contains(stack)) return -1;
            return stack.Bag.IsGrid ? stack.Bag.IndexFor(stack.Cell, stack.Rotated) : stack.Bag.List.IndexOf(stack);
        }

        /// <summary>How many of the item are carried (storage bags not counted unless asked).</summary>
        public int Count(ItemDefinition item, bool includeStorage = false)
        {
            int count = 0;
            foreach (InventoryBag bag in bags)
            {
                if (includeStorage || !bag.IsStorage) count += bag.Count(item);
            }
            return count;
        }

        public bool Has(ItemDefinition item, int count = 1) => Count(item) >= count;

        /// <summary>Is the stack in this inventory (in any bag)?</summary>
        public bool Contains(ItemStack stack) => stack != null && stack.Count > 0 && stack.Bag != null && bags.Contains(stack.Bag);

        /// <summary>The stack with that instance id, or null.</summary>
        public ItemStack Find(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return null;

            foreach (InventoryBag bag in bags)
            {
                foreach (ItemStack stack in bag.List)
                {
                    if (stack.InstanceId == instanceId) return stack;
                }
            }
            return null;
        }

        /// <summary>Adds every carried stack of the item to results (not storage).</summary>
        public void FindAll(ItemDefinition item, List<ItemStack> results)
        {
            foreach (InventoryBag bag in bags)
            {
                if (bag.IsStorage) continue;
                foreach (ItemStack stack in bag.List)
                {
                    if (stack.Item == item) results.Add(stack);
                }
            }
        }

        /// <summary>
        /// How many more of the item would fit, counting overflow bags (and equipped stacks of it). For items with an
        /// amount, ones holding that amount (negative = full).
        /// </summary>
        public int RoomFor(ItemDefinition item, float amount = -1f) => RoomFor(item, amount, ItemState.Normal);

        /// <summary>The same, for ones in a state (blessed, cursed, unidentified: see ItemState).</summary>
        public int RoomFor(ItemDefinition item, float amount, ItemState state)
        {
            long room = 0;
            float each = AmountOf(item, amount);
            InventoryBag equippedBag = EquippedBag;
            if (equippedBag != null && item != null && item.Stacks)
            {
                foreach (ItemStack stack in equippedBag.List)
                {
                    if (stack.Matches(item, each, state)) room += stack.Room;
                }
            }

            var visited = new HashSet<InventoryBag>();
            for (InventoryBag bag = HomeOf(item); bag != null && visited.Add(bag); bag = NextOverflow(bag, item))
            {
                room += bag.RoomFor(item, each, state);
                if (room >= int.MaxValue) return int.MaxValue;
            }
            return (int)room;
        }

        // ---- Changing ----

        /// <summary>
        /// Picks up items. Returns how many went in (less than count when the bags are full). Equipped stacks of the
        /// item are topped up first (when equipped items have their own bag), then its home bag and overflow.
        /// </summary>
        public int Add(ItemDefinition item, int count = 1) => Add(item, count, -1f);

        /// <summary>
        /// Picks up items that hold an amount (ItemDefinition.HasAmount): each holds <paramref name="amount"/>, clamped
        /// to the item's max (negative = full). They only stack with ones holding the same amount. For other items
        /// the amount is ignored. Returns how many went in.
        /// </summary>
        public int Add(ItemDefinition item, int count, float amount) => Add(item, count, amount, ItemState.Normal);

        /// <summary>
        /// Picks up items in a state (blessed, cursed, unidentified: see ItemState), each holding
        /// <paramref name="amount"/> (negative = full; ignored for items without an amount). They only stack with ones in
        /// the same state. Returns how many went in.
        /// </summary>
        public int Add(ItemDefinition item, int count, float amount, ItemState state)
        {
            if (item == null || count <= 0) return 0;
            amount = AmountOf(item, amount);

            int left = count - TopUp(EquippedBag, item, count, amount, state);
            if (left <= 0) return count;

            InventoryBag bag = HomeOf(item);
            if (bag == null)
            {
                Debug.LogWarning($"{name}: no inventory bag takes '{item.DisplayName}' (category {(item.Category != null ? item.Category.name : "none")}).", this);
                return count - left;
            }

            var visited = new HashSet<InventoryBag>();
            while (bag != null && left > 0 && visited.Add(bag))
            {
                left -= Put(bag, item, left, amount, state);
                bag = NextOverflow(bag, item);
            }

            return count - left;
        }

        /// <summary>Takes up to count from a stack. Returns how many were taken.</summary>
        public int Remove(ItemStack stack, int count = 1)
        {
            if (!Contains(stack) || count <= 0) return 0;

            int previous = stack.Count;
            int taken = Mathf.Min(count, previous);
            stack.Count = previous - taken;

            if (stack.Count == 0)
            {
                stack.Bag.List.Remove(stack);
                stack.Bag = null;
            }

            StackChanged?.Invoke(stack, previous);
            return taken;
        }

        /// <summary>Takes up to count of an item, from carried stacks (not storage), smallest stacks first. Returns how many were taken.</summary>
        public int Remove(ItemDefinition item, int count = 1)
        {
            var found = new List<ItemStack>();
            FindAll(item, found);
            found.Sort((a, b) => a.Count.CompareTo(b.Count));

            int taken = 0;
            foreach (ItemStack stack in found)
            {
                if (taken >= count) break;
                taken += Remove(stack, count - taken);
            }
            return taken;
        }

        /// <summary>
        /// Moves up to count from a stack into another bag of this inventory (into storage and back out). The bag must
        /// take the item; storage bags take anything moved in. A whole stack that does not stack with others keeps
        /// its identity (its InstanceId). Returns how many moved.
        /// </summary>
        public int Move(ItemStack stack, InventoryBag to, int count = int.MaxValue)
        {
            if (!Contains(stack) || to == null || to == stack.Bag || !bags.Contains(to) || to.HoldsEquipped) return 0;
            if (!to.IsStorage && !to.Accepts(stack.Item)) return 0;

            count = Mathf.Min(count, stack.Count);
            if (count <= 0) return 0;

            if (count == stack.Count && !MergesInto(stack.Item, stack.Amount, stack.State, to))
            {
                if (!to.HasRoomForNew(stack.Item)) return 0;

                int previous = stack.Count;
                if (to.IsGrid && to.TryFindPlace(stack.Item, out Vector2Int cell, out bool rotated))
                {
                    stack.Cell = cell;
                    stack.Rotated = rotated;
                }
                stack.Bag.List.Remove(stack);
                stack.Bag = to;
                to.List.Add(stack);
                StackChanged?.Invoke(stack, previous);
                return count;
            }

            int moved = Put(to, stack.Item, count, stack.Amount, stack.State);
            Remove(stack, moved);
            return moved;
        }

        /// <summary>
        /// Moves a stack to another place in its own bag: it ends up at index (clamped to the bag, so anything past
        /// the end puts it last) and the stacks in between shift along. Returns false if nothing moved.
        /// In a grid bag the index is a cell (y * Columns + x, plus InventoryBag.RotatedFlag for it turned a quarter
        /// turn, else upright) and this is <see cref="Place(ItemStack, Vector2Int, bool)"/>; an index that is no cell
        /// does nothing.
        /// </summary>
        public bool Reorder(ItemStack stack, int index)
        {
            if (!Contains(stack)) return false;
            if (stack.Bag.IsGrid)
                return stack.Bag.IsCellIndex(index) && Place(stack, stack.Bag.CellAt(index), InventoryBag.IsRotatedIndex(index));

            List<ItemStack> list = stack.Bag.List;
            int from = list.IndexOf(stack);
            int to = Mathf.Clamp(index, 0, list.Count - 1);
            if (from == to) return false;

            list.RemoveAt(from);
            list.Insert(to, stack);
            StackChanged?.Invoke(stack, stack.Count);
            return true;
        }

        /// <summary>
        /// Moves a stack to a cell of its grid bag (its top-left goes there). If its cells are free it just moves.
        /// If they cover one other stack: a stack of the same item with room takes as many as fit (the rest stay
        /// put); anything else swaps, going where the moved stack was if it fits there, else wherever it fits.
        /// Returns false, changing nothing, when the stack would leave the grid, covers more than one stack, or the
        /// one in the way has nowhere to go.
        /// </summary>
        public bool Place(ItemStack stack, Vector2Int cell) => stack != null && Place(stack, cell, stack.Rotated);

        /// <summary>
        /// <see cref="Place(ItemStack, Vector2Int)"/>, upright or turned a quarter turn (rotated: it covers its item's
        /// GridSize with x and y swapped). The same cell with the other turn rotates it in place, if it fits.
        /// </summary>
        public bool Place(ItemStack stack, Vector2Int cell, bool rotated)
        {
            if (!Contains(stack) || !stack.Bag.IsGrid) return false;

            InventoryBag bag = stack.Bag;
            var area = new RectInt(cell, InventoryBag.SizeOf(stack.Item, rotated));
            if (!bag.InBounds(area)) return false;
            if (cell == stack.Cell && rotated == stack.Rotated) return false;

            var under = new List<ItemStack>();
            bag.StacksUnder(area, under, stack);
            if (under.Count == 0)
            {
                stack.Cell = cell;
                stack.Rotated = rotated;
                StackChanged?.Invoke(stack, stack.Count);
                return true;
            }
            if (under.Count > 1) return false;

            ItemStack other = under[0];
            if (stack.Item.Stacks && other.Matches(stack.Item, stack.Amount, stack.State))
            {
                if (other.Room <= 0) return false;
                int previous = other.Count;
                int moved = Mathf.Min(stack.Count, other.Room);
                other.Count += moved;
                StackChanged?.Invoke(other, previous);
                Remove(stack, moved);
                return true;
            }

            // Swap: the other one goes where this one was, or wherever it fits around it.
            Vector2Int from = stack.Cell;
            bool fromRotated = stack.Rotated;
            stack.Cell = cell;
            stack.Rotated = rotated;
            Vector2Int otherCell;
            bool otherRotated = other.Rotated;
            if (bag.Fits(other.Size, from, other)) otherCell = from;
            else if (!bag.TryFindPlace(other.Item, out otherCell, out otherRotated, other))
            {
                stack.Cell = from;
                stack.Rotated = fromRotated;
                return false;
            }

            other.Cell = otherCell;
            other.Rotated = otherRotated;
            StackChanged?.Invoke(stack, stack.Count);
            StackChanged?.Invoke(other, other.Count);
            return true;
        }

        /// <summary>
        /// For Equipment: moves a whole stack, as it is (same InstanceId, never merged), to a place in another bag
        /// (or its own), whatever that bag takes and however full it is. Callers check. In a grid bag the index is a
        /// cell: the stack goes there if it fits, else wherever it fits, else to that cell anyway (covering others,
        /// so it is never lost).
        /// </summary>
        internal void Relocate(ItemStack stack, InventoryBag to, int index)
        {
            if (!Contains(stack) || to == null || !bags.Contains(to)) return;

            int previous = stack.Count;
            if (to.IsGrid)
            {
                stack.Cell = CellFor(to, stack.Item, index, out bool rotated, stack);
                stack.Rotated = rotated;
            }
            stack.Bag.List.Remove(stack);
            stack.Bag = to;
            to.List.Insert(Mathf.Clamp(index, 0, to.List.Count), stack);
            StackChanged?.Invoke(stack, previous);
        }

        /// <summary>
        /// For Equipment: a new stack of the item (up to its stack limit) straight into one of this inventory's bags,
        /// however full it is. Callers check. Returns it, or null (no bag, no item, nothing to add, not one of these bags).
        /// </summary>
        internal ItemStack AddNewStack(InventoryBag bag, ItemDefinition item, int count, float amount, ItemState state)
        {
            if (bag == null || item == null || count <= 0 || !bags.Contains(bag)) return null;
            return CreateStack(bag, item, Mathf.Min(count, item.StackLimit), null, AmountOf(item, amount), state: state);
        }

        /// <summary>
        /// Where one of the item goes in a grid bag when asked for a cell index (with its turn): there if it fits, else
        /// the first place it fits (upright, then turned), else the asked-for cell kept inside the grid (or the top-left).
        /// </summary>
        static Vector2Int CellFor(InventoryBag bag, ItemDefinition item, int index, out bool rotated, ItemStack ignore = null)
        {
            bool asked = bag.IsCellIndex(index);
            rotated = asked && InventoryBag.IsRotatedIndex(index);
            Vector2Int size = InventoryBag.SizeOf(item, rotated);
            if (asked && bag.Fits(size, bag.CellAt(index), ignore)) return bag.CellAt(index);
            bool askedRotated = rotated;
            if (bag.TryFindPlace(item, out Vector2Int cell, out rotated, ignore)) return cell;
            rotated = askedRotated;
            return asked ? Inside(bag, size, bag.CellAt(index)) : Vector2Int.zero;
        }

        /// <summary>The cell moved so that something covering size cells stays inside the grid (as far as it can).</summary>
        static Vector2Int Inside(InventoryBag bag, Vector2Int size, Vector2Int cell)
        {
            return new Vector2Int(Mathf.Clamp(cell.x, 0, Mathf.Max(0, bag.Columns - size.x)),
                                  Mathf.Clamp(cell.y, 0, Mathf.Max(0, bag.Rows - size.y)));
        }

        /// <summary>
        /// For Equipment: the Equipped bag, added (unlimited, id "Equipped") if the inventory has none.
        /// </summary>
        internal InventoryBag EnsureEquippedBag()
        {
            InventoryBag bag = EquippedBag;
            if (bag != null) return bag;

            string id = "Equipped";
            while (GetBag(id) != null) id += "+";
            bag = new InventoryBag(id) { HoldsEquipped = true };
            bags.Add(bag);
            return bag;
        }

        /// <summary>
        /// Sets what one of the stack holds (items with an amount), clamped to 0..max. A stack of one just changes; from
        /// a bigger stack one comes off as its own stack, next to it in the same bag (even a full one, so it is never
        /// lost). Returns the stack that now holds it, or null. Nothing is removed at 0: see <see cref="TakeAmount"/>.
        /// </summary>
        public ItemStack SetAmount(ItemStack stack, float amount)
        {
            if (!Contains(stack) || !stack.Item.HasAmount) return null;
            amount = Mathf.Clamp(amount, 0f, stack.Item.MaxAmount);
            if (stack.Count == 1)
            {
                if (Mathf.Abs(stack.Amount - amount) <= 1e-5f) return stack;
                stack.Amount = amount;
                StackChanged?.Invoke(stack, stack.Count);
                return stack;
            }

            InventoryBag bag = stack.Bag;
            int index = bag.List.IndexOf(stack);
            Remove(stack, 1);
            var one = new ItemStack(stack.Item, 1, null, amount, stack.State) { Bag = bag };
            // In a grid it needs cells of its own; with none free it covers the stack it came off (never lost).
            if (bag.IsGrid)
            {
                bool found = bag.TryFindPlace(stack.Item, out Vector2Int cell, out bool rotated);
                one.Cell = found ? cell : stack.Cell;
                one.Rotated = found ? rotated : stack.Rotated;
            }
            bag.List.Insert(Mathf.Clamp(index + 1, 0, bag.List.Count), one);
            StackChanged?.Invoke(one, 0);
            return one;
        }

        /// <summary>
        /// Takes some of what one of the stack holds (items with an amount). If that empties it and
        /// <paramref name="removeWhenEmpty"/> is on, that one is removed. Returns how much was taken.
        /// </summary>
        public float TakeAmount(ItemStack stack, float amount, bool removeWhenEmpty = true)
        {
            if (!Contains(stack) || !stack.Item.HasAmount || amount <= 0f) return 0f;
            float taken = Mathf.Min(amount, stack.Amount);
            float left = stack.Amount - taken;
            if (left <= ItemStack.AmountTolerance && removeWhenEmpty) Remove(stack, 1);
            else SetAmount(stack, left);
            return taken;
        }

        /// <summary>
        /// Changes a stack's state (blessed, cursed, identified: see ItemState). The whole stack changes. Returns false
        /// if it isn't in the inventory or nothing changed.
        /// </summary>
        public bool SetState(ItemStack stack, ItemState state)
        {
            if (!Contains(stack) || stack.State == state) return false;
            stack.State = state;
            StackChanged?.Invoke(stack, stack.Count);
            return true;
        }

        /// <summary>Its owner now knows whether the stack is blessed or cursed. False if it already was known.</summary>
        public bool Identify(ItemStack stack) => stack != null && SetState(stack, stack.State.Identified());

        /// <summary>
        /// Wears an item that has a durability (ItemDefinition.Durability) by <paramref name="uses"/>. When its wear
        /// reaches the durability it breaks: it is taken out of the inventory (and unequipped, cursed or not) and
        /// <see cref="Broke"/> is raised. Returns true if it broke. Items that never break are left alone. Call it on
        /// the server for networked inventories.
        /// </summary>
        public bool Wear(ItemStack stack, int uses = 1)
        {
            if (stack == null || uses <= 0 || !Contains(stack) || !stack.Item.Breaks) return false;
            ItemState worn = stack.State.Worn(uses);
            if (worn.wear < stack.Item.Durability)
            {
                SetState(stack, worn);
                return false;
            }
            ItemDefinition item = stack.Item;
            Remove(stack, stack.Count);
            Broke?.Invoke(item);
            return true;
        }

        /// <summary>The amount one of an item holds: <paramref name="amount"/> clamped to its max (negative = full); 0 for items without one.</summary>
        public static float AmountOf(ItemDefinition item, float amount)
        {
            if (item == null || !item.HasAmount) return 0f;
            return amount < 0f ? item.MaxAmount : Mathf.Min(amount, item.MaxAmount);
        }

        /// <summary>Empties every bag.</summary>
        public void Clear()
        {
            foreach (InventoryBag bag in bags)
            {
                for (int i = bag.List.Count - 1; i >= 0; i--) Remove(bag.List[i], int.MaxValue);
            }
        }

        bool MergesInto(ItemDefinition item, float amount, ItemState state, InventoryBag bag)
        {
            if (!item.Stacks) return false;
            foreach (ItemStack other in bag.List)
            {
                if (other.Matches(item, amount, state) && other.Room > 0) return true;
            }
            return false;
        }

        InventoryBag NextOverflow(InventoryBag bag, ItemDefinition item)
        {
            if (string.IsNullOrEmpty(bag.OverflowTo)) return null;

            InventoryBag next = GetBag(bag.OverflowTo);
            if (next == null || next.HoldsEquipped) return null;
            return next.IsStorage || next.Accepts(item) ? next : null;
        }

        /// <summary>Adds to the bag's stacks of the item that have room, making no new ones. Returns how many.</summary>
        int TopUp(InventoryBag bag, ItemDefinition item, int count, float each, ItemState state)
        {
            if (bag == null || !item.Stacks) return 0;

            int left = count;
            foreach (ItemStack stack in bag.List)
            {
                if (left <= 0) break;
                if (!stack.Matches(item, each, state) || stack.Room <= 0) continue;

                int previous = stack.Count;
                int amount = Mathf.Min(left, stack.Room);
                stack.Count += amount;
                left -= amount;
                StackChanged?.Invoke(stack, previous);
            }
            return count - left;
        }

        /// <summary>Puts as many as fit into one bag, whatever it takes (callers check). Returns how many.</summary>
        int Put(InventoryBag bag, ItemDefinition item, int count, float each, ItemState state)
        {
            int left = count;

            if (item.Stacks)
            {
                foreach (ItemStack stack in bag.List)
                {
                    if (left <= 0) break;
                    if (!stack.Matches(item, each, state) || stack.Room <= 0) continue;

                    int previous = stack.Count;
                    int amount = Mathf.Min(left, stack.Room);
                    stack.Count += amount;
                    left -= amount;
                    StackChanged?.Invoke(stack, previous);
                }
            }

            while (left > 0 && bag.HasRoomForNew(item))
            {
                int amount = Mathf.Min(left, item.StackLimit);
                CreateStack(bag, item, amount, null, each, state: state);
                left -= amount;
            }

            return count - left;
        }

        /// <summary>A new stack in the bag. In a grid bag at the cell given, else the first cell it fits at (else the top-left).</summary>
        ItemStack CreateStack(InventoryBag bag, ItemDefinition item, int count, string instanceId, float amount = -1f,
            Vector2Int? cell = null, bool rotated = false, ItemState state = default)
        {
            var stack = new ItemStack(item, count, instanceId, amount, state) { Bag = bag };
            if (bag.IsGrid)
            {
                if (cell.HasValue)
                {
                    stack.Cell = cell.Value;
                    stack.Rotated = rotated;
                }
                else
                {
                    stack.Cell = CellFor(bag, item, -1, out bool found);
                    stack.Rotated = found;
                }
            }
            bag.List.Add(stack);
            StackChanged?.Invoke(stack, 0);
            return stack;
        }

        static ItemState StateOf(InventorySnapshot.Stack saved) => new ItemState(saved.blessing, saved.unidentified, saved.wear);

        // What a saved one holds (negative = full).
        static float SavedAmount(ItemDefinition item, float saved) => AmountOf(item, saved);

        // ---- Saving ----

        public InventorySnapshot Capture()
        {
            var snapshot = new InventorySnapshot();
            foreach (InventoryBag bag in bags)
            {
                foreach (ItemStack stack in bag.List)
                {
                    snapshot.stacks.Add(new InventorySnapshot.Stack
                    {
                        bag = bag.Id,
                        item = stack.Item.Id,
                        count = stack.Count,
                        instance = stack.InstanceId,
                        amount = stack.Amount,
                        x = stack.Cell.x,
                        y = stack.Cell.y,
                        placed = bag.IsGrid,
                        rotated = bag.IsGrid && stack.Rotated,
                        blessing = stack.State.blessing,
                        unidentified = stack.State.unidentified,
                        wear = stack.State.wear,
                    });
                }
            }
            return snapshot;
        }

        /// <summary>
        /// Replaces the contents with saved ones. Items are found by id in the database (the one passed, else this
        /// component's). Restore Equipment after this, since emptying the bags unequips everything.
        /// </summary>
        public void Restore(InventorySnapshot snapshot, ItemDatabase itemDatabase = null)
        {
            if (snapshot == null) return;

            itemDatabase ??= database;
            if (itemDatabase == null)
            {
                Debug.LogError($"{name}: Inventory.Restore needs an Item Database to find items by id.", this);
                return;
            }

            Clear();

            foreach (InventorySnapshot.Stack saved in snapshot.stacks)
            {
                ItemDefinition item = itemDatabase.Find(saved.item);
                if (item == null)
                {
                    Debug.LogWarning($"{name}: saved item '{saved.item}' is not in the item database; skipped.", this);
                    continue;
                }

                InventoryBag bag = GetBag(saved.bag) ?? HomeOf(item);
                if (bag == null)
                {
                    Debug.LogWarning($"{name}: no bag for saved item '{saved.item}'; skipped.", this);
                    continue;
                }

                // In a grid bag: where it was, if that is still free (an old save, a smaller grid: wherever it fits).
                Vector2Int? cell = null;
                if (bag.IsGrid && saved.placed && bag.Fits(InventoryBag.SizeOf(item, saved.rotated), new Vector2Int(saved.x, saved.y)))
                    cell = new Vector2Int(saved.x, saved.y);
                // A save from before the item's Max Stack went down holds more than a stack now may: the rest go in
                // stacks of their own, while there is room.
                int count = Mathf.Max(1, saved.count);
                int first = Mathf.Min(count, item.StackLimit);
                float amount = SavedAmount(item, saved.amount);
                ItemState state = StateOf(saved);
                CreateStack(bag, item, first, saved.instance, amount, cell, saved.rotated, state);
                for (int left = count - first; left > 0;)
                {
                    if (bag.RoomFor(item, amount, state) <= 0)
                    {
                        Debug.LogWarning($"{name}: no room for {left} more saved '{saved.item}' (it no longer stacks that high); skipped.", this);
                        break;
                    }
                    int part = Mathf.Min(left, item.StackLimit);
                    CreateStack(bag, item, part, null, amount, null, false, state);
                    left -= part;
                }
            }
        }

        /// <summary>
        /// Makes the contents match a snapshot, keeping the stacks that are still there (same instance id) instead of
        /// emptying the bags first like Restore does, so equipment pointing at them stays put and only real changes
        /// raise StackChanged. For a copy kept in step with an inventory somewhere else (a networked player): the
        /// snapshot is taken as it is, without checking bag rules or space. Mirror Equipment after this.
        /// </summary>
        public void Mirror(InventorySnapshot snapshot, ItemDatabase itemDatabase = null)
        {
            if (snapshot == null) return;

            itemDatabase ??= database;
            if (itemDatabase == null)
            {
                Debug.LogError($"{name}: Inventory.Mirror needs an Item Database to find items by id.", this);
                return;
            }

            var order = new Dictionary<ItemStack, int>();
            var changed = new HashSet<ItemStack>();
            foreach (InventorySnapshot.Stack saved in snapshot.stacks)
            {
                ItemDefinition item = itemDatabase.Find(saved.item);
                if (item == null)
                {
                    Debug.LogWarning($"{name}: item '{saved.item}' is not in the item database; skipped.", this);
                    continue;
                }

                InventoryBag bag = GetBag(saved.bag) ?? HomeOf(item);
                if (bag == null) continue;

                int count = Mathf.Max(1, saved.count);
                float amount = SavedAmount(item, saved.amount);
                Vector2Int? cell = bag.IsGrid && saved.placed ? new Vector2Int(saved.x, saved.y) : (Vector2Int?)null;
                ItemStack stack = Find(saved.instance);
                if (stack != null && stack.Item == item && !order.ContainsKey(stack))
                {
                    int previous = stack.Count;
                    bool moved = stack.Bag != bag;
                    if (moved)
                    {
                        stack.Bag.List.Remove(stack);
                        stack.Bag = bag;
                        bag.List.Add(stack);
                    }
                    stack.Count = count;
                    bool refilled = Mathf.Abs(stack.Amount - amount) > 1e-5f;
                    stack.Amount = amount;
                    ItemState state = StateOf(saved);
                    bool restated = stack.State != state;
                    stack.State = state;
                    bool shifted = cell.HasValue && (stack.Cell != cell.Value || stack.Rotated != saved.rotated);
                    if (cell.HasValue)
                    {
                        stack.Cell = cell.Value;
                        stack.Rotated = saved.rotated;
                    }
                    else if (moved && bag.IsGrid)
                    {
                        stack.Cell = CellFor(bag, item, -1, out bool turned, stack);
                        stack.Rotated = turned;
                    }
                    if (moved || previous != count || refilled || shifted || restated)
                    {
                        changed.Add(stack);
                        StackChanged?.Invoke(stack, previous);
                    }
                }
                else
                {
                    stack = CreateStack(bag, item, count, saved.instance, amount, cell, saved.rotated, StateOf(saved));
                    changed.Add(stack);
                }

                order[stack] = order.Count;
            }

            foreach (InventoryBag bag in bags)
            {
                for (int i = bag.List.Count - 1; i >= 0; i--)
                {
                    if (!order.ContainsKey(bag.List[i])) Remove(bag.List[i], int.MaxValue);
                }

                var before = new List<ItemStack>(bag.List);
                bag.List.Sort((a, b) => order[a].CompareTo(order[b]));

                // Only the order changed (Reorder on the original): say so for the stacks that moved.
                for (int i = 0; i < before.Count; i++)
                {
                    ItemStack stack = bag.List[i];
                    if (stack != before[i] && changed.Add(stack)) StackChanged?.Invoke(stack, stack.Count);
                }
            }
        }
    }
}
