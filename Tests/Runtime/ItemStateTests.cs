using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace InventorySystem.Tests
{
    /// <summary>ItemState: blessed / cursed / unidentified stacks, saving them, cursed equipment sticking, equip identifies.</summary>
    public class ItemStateTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        readonly List<Object> made = new List<Object>();
        ItemDatabase database;
        WeaponItem sword, axe;
        ItemDefinition coin;

        [SetUp]
        public void SetUp()
        {
            sword = Make<WeaponItem>("Test Sword");
            axe = Make<WeaponItem>("Test Axe");
            coin = Make<ItemDefinition>("Test Coin");
            typeof(ItemDefinition).GetField("maxStack", Private).SetValue(coin, 99);
            database = Make<ItemDatabase>("Test Database");
            var items = (List<ItemDefinition>)typeof(ItemDatabase).GetField("items", Private).GetValue(database);
            items.AddRange(new ItemDefinition[] { sword, axe, coin });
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

        Equipment Character(bool stick = true, bool identify = true)
        {
            var go = new GameObject("Character");
            go.SetActive(false);
            made.Add(go);
            var inventory = go.AddComponent<Inventory>();
            inventory.Database = database;
            var bags = (List<InventoryBag>)typeof(Inventory).GetField("bags", Private).GetValue(inventory);
            bags.Clear();
            bags.Add(new InventoryBag("Bag", true, 8));
            var equipment = go.AddComponent<Equipment>();
            typeof(Equipment).GetField("equippedItemsLeaveTheBag", Private).SetValue(equipment, true);
            typeof(Equipment).GetField("layout", Private).SetValue(equipment,
                new Equipment.Layout { rightHand = 2, leftHand = 1, rings = 0, quickItems = 0, spells = 0 });
            equipment.CursedItemsStick = stick;
            equipment.EquippingIdentifies = identify;
            go.SetActive(true);
            return equipment;
        }

        static ItemStack StackOf(Inventory inventory, ItemDefinition item, ItemState state)
        {
            var found = new List<ItemStack>();
            inventory.FindAll(item, found);
            return found.Find(s => s.State == state);
        }

        [UnityTest]
        public IEnumerator DifferentStatesDontStack()
        {
            Inventory inventory = Character().Inventory;
            yield return null;
            inventory.Add(coin, 3, -1f, ItemState.Normal);
            inventory.Add(coin, 2, -1f, new ItemState(1));
            inventory.Add(coin, 1, -1f, ItemState.Normal);
            var found = new List<ItemStack>();
            inventory.FindAll(coin, found);
            Assert.That(found.Count, Is.EqualTo(2));
            Assert.That(StackOf(inventory, coin, ItemState.Normal).Count, Is.EqualTo(4));
            Assert.That(StackOf(inventory, coin, new ItemState(1)).Count, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator StateIsSavedAndRestored()
        {
            Inventory inventory = Character().Inventory;
            yield return null;
            inventory.Add(sword, 1, -1f, new ItemState(-1, true));
            InventorySnapshot snapshot = inventory.Capture();
            inventory.Clear();
            inventory.Restore(snapshot);
            ItemStack stack = StackOf(inventory, sword, new ItemState(-1, true));
            Assert.That(stack, Is.Not.Null);
            Assert.That(stack.IsIdentified, Is.False);

            var copy = Character().Inventory;
            yield return null;
            copy.Mirror(snapshot);
            Assert.That(StackOf(copy, sword, new ItemState(-1, true)), Is.Not.Null, "mirrored too");
        }

        [UnityTest]
        public IEnumerator EquippingIdentifies()
        {
            Equipment equipment = Character();
            yield return null;
            Inventory inventory = equipment.Inventory;
            inventory.Add(sword, 1, -1f, new ItemState(1, true));
            ItemStack stack = StackOf(inventory, sword, new ItemState(1, true));
            Assert.That(equipment.Equip(stack, EquipSlotType.RightHand, 0), Is.True);
            Assert.That(stack.IsIdentified, Is.True);
            Assert.That(stack.Blessing, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CursedEquipmentSticks()
        {
            Equipment equipment = Character();
            yield return null;
            Inventory inventory = equipment.Inventory;
            inventory.Add(sword, 1, -1f, new ItemState(-1, true));
            inventory.Add(axe);
            ItemStack cursed = StackOf(inventory, sword, new ItemState(-1, true));
            ItemStack plain = StackOf(inventory, axe, ItemState.Normal);

            Assert.That(equipment.Equip(cursed, EquipSlotType.RightHand, 0), Is.True);
            Assert.That(equipment.IsStuck(cursed), Is.True);
            equipment.Unequip(EquipSlotType.RightHand, 0);
            Assert.That(equipment.InHand(EquipSlotType.RightHand), Is.SameAs(cursed), "won't unequip");
            Assert.That(equipment.Equip(plain, EquipSlotType.RightHand, 0), Is.False, "won't be replaced");
            Assert.That(equipment.Equip(plain, EquipSlotType.RightHand, 1), Is.True, "other slots are fine");
            Assert.That(equipment.Cycle(EquipSlotType.RightHand), Is.False, "can't switch away from it");
            Assert.That(equipment.InHand(EquipSlotType.RightHand), Is.SameAs(cursed));

            equipment.CurseHolds = _ => false;
            Assert.That(equipment.IsStuck(cursed), Is.False);
            Assert.That(equipment.Cycle(EquipSlotType.RightHand), Is.True, "free once the curse lets go");
        }

        [UnityTest]
        public IEnumerator CursedItemsComeOffWhenStickingIsOff()
        {
            Equipment equipment = Character(stick: false);
            yield return null;
            Inventory inventory = equipment.Inventory;
            inventory.Add(sword, 1, -1f, new ItemState(-1));
            ItemStack cursed = StackOf(inventory, sword, new ItemState(-1));
            equipment.Equip(cursed, EquipSlotType.RightHand, 0);
            equipment.Unequip(EquipSlotType.RightHand, 0);
            Assert.That(equipment.IsEquipped(cursed), Is.False);
        }

        [UnityTest]
        public IEnumerator WearingOutBreaksItAndFreesACurse()
        {
            sword.Durability = 3;
            Equipment equipment = Character();
            yield return null;
            Inventory inventory = equipment.Inventory;
            inventory.Add(sword, 1, -1f, new ItemState(-1, true));
            ItemStack cursed = StackOf(inventory, sword, new ItemState(-1, true));
            Assert.That(equipment.Equip(cursed, EquipSlotType.RightHand, 0), Is.True);
            ItemDefinition broke = null;
            inventory.Broke += item => broke = item;

            Assert.That(inventory.Wear(cursed), Is.False);
            Assert.That(cursed.Durability, Is.EqualTo(2));
            Assert.That(inventory.Wear(cursed), Is.False);
            Assert.That(equipment.IsStuck(cursed), Is.True, "still stuck while it lasts");
            Assert.That(inventory.Wear(cursed), Is.True);
            Assert.That(broke, Is.SameAs(sword));
            Assert.That(inventory.Contains(cursed), Is.False);
            Assert.That(equipment.InHand(EquipSlotType.RightHand), Is.Null, "breaking takes it off");
        }

        [UnityTest]
        public IEnumerator WearIsSavedAndItemsWithoutDurabilityNeverBreak()
        {
            sword.Durability = 10;
            Inventory inventory = Character().Inventory;
            yield return null;
            inventory.Add(sword);
            inventory.Add(axe);
            ItemStack stack = StackOf(inventory, sword, ItemState.Normal);
            inventory.Wear(stack, 4);
            Assert.That(stack.State.wear, Is.EqualTo(4));
            Assert.That(stack.DurabilityLeft, Is.EqualTo(0.6f).Within(1e-4f));
            InventorySnapshot snapshot = inventory.Capture();
            inventory.Clear();
            inventory.Restore(snapshot);
            Assert.That(StackOf(inventory, sword, new ItemState(0, false, 4)), Is.Not.Null);

            ItemStack plain = StackOf(inventory, axe, ItemState.Normal);
            Assert.That(inventory.Wear(plain, 100), Is.False);
            Assert.That(inventory.Contains(plain), Is.True);
            Assert.That(plain.State.wear, Is.EqualTo(0));
        }
    }
}
