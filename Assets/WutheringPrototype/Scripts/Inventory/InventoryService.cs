using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Very small inventory facade. Item ids live in <see cref="PrototypeGameState"/>,
    /// this component exposes the resolved <see cref="ItemData"/> for UI + AI.
    /// </summary>
    public class InventoryService : MonoBehaviour
    {
        public IReadOnlyList<string> ItemIds =>
            ProtoServices.State != null ? ProtoServices.State.Items : new List<string>();

        public List<ItemData> ResolvedItems()
        {
            var list = new List<ItemData>();
            if (ProtoServices.State == null || ProtoServices.Database == null) return list;
            var ids = ProtoServices.State.Items;
            for (int i = 0; i < ids.Count; i++)
            {
                ItemData data = ProtoServices.Database.FindItem(ids[i]);
                if (data != null) list.Add(data);
            }
            return list;
        }

        public bool HasItem(string id)
        {
            return ProtoServices.State != null && ProtoServices.State.HasItem(id);
        }

        /// <summary>Picks up the item referenced by the interactable. Returns false when it has none.</summary>
        public bool Pickup(Interactable target)
        {
            if (target == null || target.Data == null) return false;
            InteractionEntryData data = target.Data;
            if (string.IsNullOrEmpty(data.grantedItemId)) return false;

            bool first = !ProtoServices.State.HasItem(data.grantedItemId);
            ProtoServices.State.AddItem(data.grantedItemId);
            ProtoServices.State.MarkInvestigated(data.id);

            ItemData item = ProtoServices.Database.FindItem(data.grantedItemId);
            string label = item != null ? item.displayName : data.grantedItemId;
            ProtoServices.UI?.ShowToast(first ? $"获得道具：{label}" : $"{label} 已在背包中");

            ProtoServices.Inspect?.Exit();
            ProtoServices.Events?.Evaluate();
            return true;
        }
    }
}
