using System;
using System.Collections.Generic;
using CharacterStats;
using UnityEngine;

namespace InventorySystem
{
    /// <summary>
    /// An item that is used up (or not, with Consumed On Use off): goes in quick item slots, and Equipment.UseQuickItem
    /// uses the selected one. Out of the box it restores pools (health, stamina...); subclass and override Use for
    /// anything else (throwables, buffs).
    ///
    /// With an amount (Max Amount above 0, a flask of so much), each use pours from what that one holds: each restore
    /// gives its Amount per point poured, and only as much is poured as the pools are missing; the rest stays in it.
    /// It is used up once it is empty. Leaves Behind is put in the inventory when one is used up (an empty flask).
    /// </summary>
    [CreateAssetMenu(menuName = "Inventory/Consumable", fileName = "Consumable Item")]
    public class ConsumableItem : ItemDefinition
    {
        [Serializable]
        public struct PoolRestore
        {
            public PoolDefinition pool;
            public float amount;
        }

        [Header("Use")]
        [Tooltip("Each use takes one from the stack. Off: it can be used forever (refill it some other way).")]
        [SerializeField] bool consumedOnUse = true;

        [Tooltip("Added to these pools of the user when used. With an amount: per point of the amount poured.")]
        [SerializeField] List<PoolRestore> restores = new List<PoolRestore>();

        [Tooltip("Optional. Put in the inventory when one is used up (an empty bottle).")]
        [SerializeField] ItemDefinition leavesBehind;

        public bool ConsumedOnUse => consumedOnUse;
        public IReadOnlyList<PoolRestore> Restores => restores;
        public ItemDefinition LeavesBehind => leavesBehind;

        void Reset()
        {
            maxStack = 99;
        }

        public override bool CanGoIn(EquipSlotType slot) => slot == EquipSlotType.QuickItem;

        /// <summary>
        /// Does what the item does to its user (the object with the Equipment, or whoever you pass). Returns false if
        /// it could not be used (then nothing is used up).
        /// </summary>
        public virtual bool Use(GameObject user)
        {
            if (user == null) return false;
            if (HasAmount) return UseAmount(user, MaxAmount) > 0f;

            if (user.TryGetComponent(out StatSheet stats))
            {
                foreach (PoolRestore restore in restores)
                {
                    if (restore.pool != null && stats.TryGetPool(restore.pool, out ResourcePool pool)) pool.Restore(restore.amount, this);
                }
            }

            return true;
        }

        /// <summary>
        /// For items with an amount: pours up to <paramref name="available"/> of it into the user's pools, only as much
        /// as they are missing (each restore gives its Amount per point). Returns how much was poured; 0 = nothing
        /// happened (all full), and then nothing is taken.
        /// </summary>
        public virtual float UseAmount(GameObject user, float available)
        {
            if (user == null || available <= 0f || !user.TryGetComponent(out StatSheet stats)) return 0f;

            float pour = 0f;
            foreach (PoolRestore restore in restores)
            {
                if (restore.pool == null || restore.amount <= 0f || !stats.TryGetPool(restore.pool, out ResourcePool pool)) continue;
                float missing = Mathf.Max(0f, pool.Max - pool.Current);
                pour = Mathf.Max(pour, Mathf.Min(available, missing / restore.amount));
            }
            if (pour <= 0f) return 0f;

            foreach (PoolRestore restore in restores)
            {
                if (restore.pool != null && stats.TryGetPool(restore.pool, out ResourcePool pool)) pool.Restore(restore.amount * pour, this);
            }
            return pour;
        }
    }
}
