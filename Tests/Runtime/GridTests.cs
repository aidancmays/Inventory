using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace InventorySystem.Tests
{
    /// <summary>Grid bags: items take their GridSize in cells, find a place, move, swap, merge, save and mirror.</summary>
    public class GridTests
    {
        readonly List<Object> made = new List<Object>();
        ItemDatabase database;
        WeaponItem knife, sword, greatSword;
        ItemDefinition coin;

        [SetUp]
        public void SetUp()
        {
            knife = Make<WeaponItem>("Test Knife");
            sword = Make<WeaponItem>("Test Sword");
            sword.GridSize = new Vector2Int(1, 2);
            greatSword = Make<WeaponItem>("Test Great Sword");
            greatSword.GridSize = new Vector2Int(1, 3);
            coin = Make<ItemDefinition>("Test Coin");
            typeof(ItemDefinition).GetField("maxStack", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(coin, 10);

            database = Make<ItemDatabase>("Test Database");
            var items = (List<ItemDefinition>)typeof(ItemDatabase).GetField("items", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(database);
            items.AddRange(new ItemDefinition[] { knife, sword, greatSword, coin });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in made)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            made.Clear();
        }

        T Make<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            made.Add(asset);
            return asset;
        }

        Inventory Grid(string name, int columns, int rows)
        {
            var go = new GameObject(name);
            made.Add(go);
            var inventory = go.AddComponent<Inventory>();
            inventory.Database = database;
            var bags = (List<InventoryBag>)typeof(Inventory).GetField("bags", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(inventory);
            bags.Clear();
            bags.Add(InventoryBag.Grid("Bag", columns, rows));
            return inventory;
        }

        static ItemStack StackOf(Inventory inventory, ItemDefinition item)
        {
            var found = new List<ItemStack>();
            inventory.FindAll(item, found);
            return found.Count > 0 ? found[0] : null;
        }

        [Test]
        public void FillsDownEachColumnFromTheLeft()
        {
            Inventory inventory = Grid("Inventory", 3, 3);
            inventory.Add(sword);
            inventory.Add(knife);
            inventory.Add(greatSword);

            Assert.AreEqual(new Vector2Int(0, 0), StackOf(inventory, sword).Cell);
            Assert.AreEqual(new Vector2Int(0, 2), StackOf(inventory, knife).Cell);
            Assert.AreEqual(new Vector2Int(1, 0), StackOf(inventory, greatSword).Cell);
        }

        [Test]
        public void RefusesWhatHasNoRoomForItsShape()
        {
            Inventory inventory = Grid("Inventory", 2, 2);
            Assert.AreEqual(0, inventory.RoomFor(greatSword));
            Assert.AreEqual(0, inventory.Add(greatSword));
            Assert.AreEqual(2, inventory.RoomFor(sword));
            Assert.AreEqual(2, inventory.Add(sword, 3));
            Assert.AreEqual(0, inventory.RoomFor(knife));
        }

        [Test]
        public void PlaceMovesIntoFreeCells()
        {
            Inventory inventory = Grid("Inventory", 3, 3);
            inventory.Add(sword);
            ItemStack stack = StackOf(inventory, sword);

            Assert.IsTrue(inventory.Place(stack, new Vector2Int(2, 1)));
            Assert.AreEqual(new Vector2Int(2, 1), stack.Cell);
            Assert.IsFalse(inventory.Place(stack, new Vector2Int(2, 2)), "would leave the grid");
            Assert.IsTrue(inventory.Reorder(stack, 0), "Reorder takes a cell index in a grid");
            Assert.AreEqual(Vector2Int.zero, stack.Cell);
        }

        [Test]
        public void PlaceSwapsWithOneStackInTheWay()
        {
            Inventory inventory = Grid("Inventory", 2, 3);
            inventory.Add(greatSword); // column 0
            inventory.Add(knife);      // (1, 0)
            ItemStack big = StackOf(inventory, greatSword);
            ItemStack small = StackOf(inventory, knife);

            Assert.IsTrue(inventory.Place(big, new Vector2Int(1, 0)));
            Assert.AreEqual(new Vector2Int(1, 0), big.Cell);
            Assert.AreEqual(Vector2Int.zero, small.Cell, "the knife goes where the great sword was");
        }

        [Test]
        public void PlaceMergesIntoTheSameItem()
        {
            Inventory inventory = Grid("Inventory", 3, 1);
            inventory.Add(coin, 6);   // (0, 0)
            inventory.Add(knife);     // (1, 0)
            inventory.Add(coin, 6);   // tops the first up to 10, then 2 in a new stack at (2, 0)

            var stacks = new List<ItemStack>();
            inventory.FindAll(coin, stacks);
            Assert.AreEqual(2, stacks.Count);
            ItemStack first = stacks[0].Count == 10 ? stacks[0] : stacks[1];
            ItemStack split = first == stacks[0] ? stacks[1] : stacks[0];
            Assert.AreEqual(new Vector2Int(2, 0), split.Cell);

            Assert.IsFalse(inventory.Place(split, first.Cell), "a full stack takes no more");
            inventory.Remove(first, 5);
            Assert.IsTrue(inventory.Place(split, first.Cell));
            Assert.AreEqual(7, first.Count);
            Assert.IsFalse(inventory.Contains(split));
        }

        [Test]
        public void RefusesToCoverTwoStacks()
        {
            Inventory inventory = Grid("Inventory", 2, 3);
            inventory.Add(knife, 3); // column 0
            inventory.Add(greatSword); // column 1
            ItemStack big = StackOf(inventory, greatSword);
            Assert.IsFalse(inventory.Place(big, Vector2Int.zero));
            Assert.AreEqual(new Vector2Int(1, 0), big.Cell);
        }

        [Test]
        public void SavesAndRestoresCells()
        {
            Inventory inventory = Grid("Inventory", 3, 3);
            inventory.Add(sword);
            inventory.Place(StackOf(inventory, sword), new Vector2Int(2, 1));
            InventorySnapshot saved = inventory.Capture();

            Inventory loaded = Grid("Loaded", 3, 3);
            loaded.Restore(saved);
            Assert.AreEqual(new Vector2Int(2, 1), StackOf(loaded, sword).Cell);
        }

        [Test]
        public void OldSavesWithoutCellsFindAPlace()
        {
            var saved = new InventorySnapshot();
            saved.stacks.Add(new InventorySnapshot.Stack { bag = "Bag", item = sword.Id, count = 1, instance = "a" });
            saved.stacks.Add(new InventorySnapshot.Stack { bag = "Bag", item = sword.Id, count = 1, instance = "b" });

            Inventory loaded = Grid("Loaded", 2, 2);
            loaded.Restore(saved);
            Assert.AreEqual(Vector2Int.zero, loaded.Find("a").Cell);
            Assert.AreEqual(new Vector2Int(1, 0), loaded.Find("b").Cell);
        }

        [Test]
        public void MirrorFollowsMoves()
        {
            Inventory original = Grid("Original", 3, 3);
            Inventory copy = Grid("Copy", 3, 3);
            original.Add(sword);
            copy.Mirror(original.Capture());
            ItemStack mirrored = copy.Find(StackOf(original, sword).InstanceId);

            var raised = new List<ItemStack>();
            copy.StackChanged += (stack, previous) => raised.Add(stack);
            original.Place(StackOf(original, sword), new Vector2Int(1, 1));
            copy.Mirror(original.Capture());

            Assert.AreEqual(new Vector2Int(1, 1), mirrored.Cell);
            CollectionAssert.Contains(raised, mirrored);
        }

        [Test]
        public void RotatesInPlaceAndOnTheWayIn()
        {
            Inventory inventory = Grid("Inventory", 3, 2);
            inventory.Add(sword);
            ItemStack stack = StackOf(inventory, sword);
            Assert.IsFalse(stack.Rotated);

            Assert.IsTrue(inventory.Place(stack, Vector2Int.zero, true), "turns in place");
            Assert.IsTrue(stack.Rotated);
            Assert.AreEqual(new Vector2Int(2, 1), stack.Size);
            Assert.IsTrue(inventory.Reorder(stack, inventory.Bags[0].IndexFor(new Vector2Int(1, 1), true)));
            Assert.AreEqual(new Vector2Int(1, 1), stack.Cell);
            Assert.IsTrue(inventory.Reorder(stack, inventory.Bags[0].IndexFor(new Vector2Int(2, 0), false)), "no flag = upright");
            Assert.IsFalse(stack.Rotated);
            Assert.IsTrue(inventory.Reorder(stack, inventory.Bags[0].IndexFor(new Vector2Int(0, 1), true)));

            // A great sword (1 x 3) only goes into a 3 x 2 grid lying down.
            Assert.AreEqual(1, inventory.Add(greatSword));
            ItemStack big = StackOf(inventory, greatSword);
            Assert.IsTrue(big.Rotated);
            Assert.AreEqual(new Vector2Int(3, 1), big.Size);
        }

        [Test]
        public void SavesTheTurn()
        {
            Inventory inventory = Grid("Inventory", 3, 3);
            inventory.Add(sword);
            inventory.Place(StackOf(inventory, sword), new Vector2Int(1, 2), true);

            Inventory loaded = Grid("Loaded", 3, 3);
            loaded.Restore(inventory.Capture());
            ItemStack stack = StackOf(loaded, sword);
            Assert.IsTrue(stack.Rotated);
            Assert.AreEqual(new Vector2Int(1, 2), stack.Cell);

            Inventory copy = Grid("Copy", 3, 3);
            copy.Mirror(inventory.Capture());
            Assert.IsTrue(StackOf(copy, sword).Rotated);
        }
    }
}
