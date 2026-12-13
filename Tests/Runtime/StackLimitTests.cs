using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace InventorySystem.Tests
{
    /// <summary>Items with Max Stack 1 never share a stack: not when added, and not when an old save held more.</summary>
    public class StackLimitTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        readonly List<Object> made = new List<Object>();
        ItemDatabase database;
        ItemDefinition candle;
        AmmoItem arrow;

        [SetUp]
        public void SetUp()
        {
            candle = Make<ItemDefinition>("Test Candle");
            arrow = Make<AmmoItem>("Test Arrow");
            typeof(ItemDefinition).GetField("maxStack", Private).SetValue(arrow, 20);
            database = Make<ItemDatabase>("Test Database");
            var items = (List<ItemDefinition>)typeof(ItemDatabase).GetField("items", Private).GetValue(database);
            items.AddRange(new ItemDefinition[] { candle, arrow });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in made)
            {
                if (o != null) Object.Destroy(o);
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

        Inventory Character()
        {
            var go = new GameObject("Character");
            go.SetActive(false);
            made.Add(go);
            var inventory = go.AddComponent<Inventory>();
            inventory.Database = database;
            var bags = (List<InventoryBag>)typeof(Inventory).GetField("bags", Private).GetValue(inventory);
            bags.Clear();
            bags.Add(new InventoryBag("Bag", true, 8));
            go.SetActive(true);
            return inventory;
        }

        static int StacksOf(Inventory inventory, ItemDefinition item)
        {
            var found = new List<ItemStack>();
            inventory.FindAll(item, found);
            return found.Count;
        }

        [UnityTest]
        public IEnumerator NonStackingItemsAddAsSeparateStacks()
        {
            Inventory inventory = Character();
            yield return null;

            Assert.That(inventory.Add(candle, 3), Is.EqualTo(3));
            Assert.That(StacksOf(inventory, candle), Is.EqualTo(3));
            Assert.That(inventory.Add(arrow, 25), Is.EqualTo(25));
            Assert.That(StacksOf(inventory, arrow), Is.EqualTo(2), "20 + 5");
        }

        [UnityTest]
        public IEnumerator AnOldSaveWithAStackTooBigIsSplit()
        {
            Inventory inventory = Character();
            yield return null;

            var snapshot = new InventorySnapshot();
            snapshot.stacks.Add(new InventorySnapshot.Stack { bag = "Bag", item = candle.Id, count = 5 });
            inventory.Restore(snapshot);

            var found = new List<ItemStack>();
            inventory.FindAll(candle, found);
            Assert.That(found.Count, Is.EqualTo(5));
            Assert.That(found.TrueForAll(s => s.Count == 1));
        }
    }
}
