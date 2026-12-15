# Changelog

## [0.8.0] - 2026-12-04

- Ammo: `EquipSlotType.Ammo` (added after Spell, so saved slot types keep their numbers), `Equipment.Layout.ammo`
  (default 0), cycled like the hands (`Cycle(EquipSlotType.Ammo)`), and `AmmoItem` (goes only in Ammo slots, stacks of
  20 by default, optional projectile model). `Equipment.ActiveAmmo`: the selected Ammo slot's stack, falling through to
  the next filled Ammo slot when that one is empty. The debug panel lists Ammo slots.
- `Inventory.Restore` keeps to each item's Max Stack: a saved stack bigger than the item now allows (a save from before
  its Max Stack went down) comes back as several stacks, while there is room.

## [0.7.0] - 2026-12-03

- Item states, roguelike style: `ItemState` (`blessing`: above 0 blessed, below 0 cursed; `unidentified`). Each
  `ItemStack` has a `State` (`Blessing`, `IsIdentified`); stacks in different states never merge.
  `Inventory.Add(item, count, amount, state)`, `RoomFor(item, amount, state)`, `InventoryBag.RoomFor(item, amount, state)`,
  `ItemStack.Matches(item, amount, state)`. `Inventory.SetState(stack, state)` and `Identify(stack)`.
- Snapshots save the state (`InventorySnapshot.Stack.blessing`, `unidentified`; old saves load as normal and known),
  `Mirror` follows changes, and `NetworkInventory` syncs it. `NetworkInventory.DroppedWithState(item, count, amount, state)`.
- `Equipment` *Cursed Items Stick*: an equipped cursed stack can't be unequipped, replaced, moved to another slot,
  dropped through `NetworkInventory`, or switched away from in a cycled slot (`IsStuck`, optional `CurseHolds` to lift it
  from code). *Equipping Identifies*: equipping identifies the stack.
- `Equipment.ExtraModifiers`: optional per-stack stat modifiers added with the item's own while it is in effect.
- Durability: `ItemDefinition.Durability` (uses before it breaks; 0 = never) and `ItemState.wear` (saved as
  `InventorySnapshot.Stack.wear`, synced by `NetworkInventory`). `Inventory.Wear(stack, uses)` wears it and, once worn
  out, takes it out (unequipping it even when cursed) and raises `Inventory.Broke`. `ItemStack.Durability`,
  `DurabilityLeft`. What counts as a use is the game's to decide.
- `ItemDefinition.FlavorText`: optional flavour text, kept apart from the description.
- `Equipment.AddInto(type, index, item, count, amount, state)`: gives new items straight into an empty slot (for handing
  things back); with Equipped Items Leave The Bag they never need bag room. Returns how many went in.

## [0.6.0] - 2026-12-02

- Grid bags (Diablo-style): `InventoryBag` *Grid*, *Columns*, *Rows* (or `InventoryBag.Grid(id, columns, rows)`). Each
  stack takes its item's `ItemDefinition.GridSize` in cells (x across, y down; default 1 x 1) at `ItemStack.Cell` (its
  top-left; `Footprint` is the whole area). New stacks go at the first cells they fit in, down each column from the left.
- In a grid bag an index is a cell (y * Columns + x): `Inventory.IndexOf`, `Reorder` and `Equipment.UnequipInto` use it,
  so `IInventoryRequests` and `NetworkInventory` need no new requests.
- `Inventory.Place(stack, cell)`: moves into free cells; onto one stack of the same item, as many as fit merge into it;
  onto one other stack, they swap (it goes where the moved one was, else wherever it fits). Refused over two or more.
- `InventoryBag.Fits`, `TryFindCell`, `StackAt`, `StacksUnder`, `InBounds`, `CellAt`, `IndexOfCell`, `IsCellIndex`,
  `HasRoomForNew(item)`. `RoomFor`, `BagWithRoomFor`, `Move` and `Add` count room by shape in grid bags.
- Equipment with Equipped Items Leave The Bag: unequipping into a grid cell swaps with one stack in the way that can
  take the slot; what an equip replaces goes into the cells the new item left, if it fits, else wherever it fits.
- Rotation: `ItemStack.Rotated` (a quarter turn: it covers GridSize with x and y swapped; `ItemStack.Size`).
  `Inventory.Place(stack, cell, rotated)`; in indexes, `InventoryBag.RotatedFlag` (`IndexFor(cell, rotated)`) asks for
  it turned, no flag = upright. Items put in without a place go upright where they first fit, else turned
  (`InventoryBag.TryFindPlace`).
- Snapshots save each stack's cell and turn (`InventorySnapshot.Stack.x`, `y`, `placed`); saves from before grids (or a grid
  that has shrunk) put stacks wherever they fit. `NetworkInventory` syncs cells and `Mirror` follows moves.

## [0.5.0] - 2026-11-30

- Items can hold an amount: `ItemDefinition` *Max Amount* (0 = none), `HasAmount`, `MaxAmount`. Each stack has an
  `ItemStack.Amount` (the same for every one in it; ones holding other amounts are separate stacks), `IsFull` and
  `Matches(item, amount)`. For things like a part-filled potion.
- `Inventory.Add(item, count, amount)`, `RoomFor(item, amount)` and `InventoryBag.RoomFor(item, amount)` (negative =
  full). `Inventory.SetAmount(stack, amount)` (from a bigger stack, one splits off into its own stack),
  `TakeAmount(stack, amount, removeWhenEmpty)`, and `Inventory.AmountOf(item, amount)`.
- Snapshots save each stack's amount (`InventorySnapshot.Stack.amount`, negative = full, so old saves load full);
  `Mirror` raises `StackChanged` when only the amount changed.
- `ConsumableItem.UseAmount(user, available)`: for items with an amount, each restore is per point and only what the
  pools are missing is poured; the rest stays in the item. *Leaves Behind*: an item put in the bag when one is used up
  (an empty bottle).
- `InventoryRequests.TakeUsed(inventory, stack, consumable, poured)`: takes what a use spent. `Equipment.UseQuickItem`
  goes through `InventoryRequests.UseHere`.
- `NetworkInventory`: owner-side use of amount items (`PourRpc`, one at a time), amounts in the synced state, and
  `DroppedWithAmount(item, count, amount)` next to `Dropped`.

## [0.4.0] - 2026-11-24

- `Inventory.Reorder(stack, index)`: move a stack to another place in its own bag (index clamped, so past the end puts
  it last). Raises `StackChanged` with the count unchanged. Also `IInventoryRequests.Reorder` (local, and an owner
  request on `NetworkInventory`).
- `Inventory.Mirror` follows order changes and raises `StackChanged` for stacks that only moved place, so a copy's UI
  redraws.
- Fix: an equipped item marked Only One Equipped can move to another slot (it used to count itself as already equipped).
- `Equipment` *Equipped Items Leave The Bag* (off by default): equipping takes the stack out of its bag into a hidden
  Equipped bag (`InventoryBag.HoldsEquipped`, added to the Inventory if there is none), keeping its InstanceId, so a slot
  is the item's own place and it frees its bag space. What it replaces goes to the slot it came from, else the space it
  left, else the first bag with room. Unequipping needs room; `Equipment.UnequipInto(type, index, bag, bagIndex)` puts it
  at a space, swapping with the stack there when the bag is full. Also on `IInventoryRequests` and `NetworkInventory`.
- Equipment *Layout*: Head, Chest, Hands and Legs switches, to leave out single armour slots.
- `Inventory.EquippedBag`, `BagWithRoomFor(item)`, `IndexOf(stack)`. `HomeOf` and overflow skip the Equipped bag and
  `Move` refuses it; `Add` tops up equipped stacks of the item first.

## [0.3.0] - 2026-11-24

- `Equipment.StowHands(source)` / `UnstowHands(source)`, `HandsStowed`, `HandsStowedChanged`: put both hands' weapons
  away (nothing held or in effect, HeldChanged reports empty hands) without touching slots or selections, for as long
  as any source wants. Local to each copy: on a networked character, drive it from synced state.

## [0.2.0] - 2026-11-24

- `IInventoryRequests` / `InventoryRequests.For(inventory)`: one way to ask for equip, unequip, select, cycle, use,
  remove, move and give that works offline and networked. The Inventory Debug Panel uses it.
- `Inventory.Mirror(snapshot)` and `Equipment.Mirror(snapshot)`: match a snapshot keeping the stacks that are still
  there, so only real changes raise events and change what is in effect.
- `Equipment.UseStartingEquipment` (set false on copies whose equipment comes from elsewhere).
- `InventorySystem.Netcode` (compiled only with Netcode for GameObjects 2.7+): `NetworkInventory`, the server's
  inventory and equipment mirrored on every machine, owner requests checked and made by the server, consumables used
  on the owner or the server, late joiners synced on spawn, `Dropped` event on the server.

## [0.1.0] - 2026-11-23

- First version, taken from Marcescence.
- Equipment no longer grants abilities or drives a weapon loadout itself: equipment items have an Effects list
  (`EquipEffect`) and Equipment raises `HeldChanged` for weapon code. `WeaponItem` holds a Prefab (GameObject).
- `ConsumableItem.Use` takes the user's GameObject. `Inventory.Database` can be set from code.
- Standalone Inventory Debug Panel (F6). Sample: Equipment.
