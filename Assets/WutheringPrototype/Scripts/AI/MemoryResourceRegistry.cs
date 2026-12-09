using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Owns the designer-authored memory resources and decides whether one may be opened.
    /// Availability is derived from the live game state, never from AI output.
    /// </summary>
    public class MemoryResourceRegistry : MonoBehaviour
    {
        public IReadOnlyList<MemoryResourceData> All
        {
            get
            {
                PrototypeRoomDatabase db = ProtoServices.Database;
                return db != null && db.memories != null
                    ? (IReadOnlyList<MemoryResourceData>)db.memories
                    : new List<MemoryResourceData>();
            }
        }

        public MemoryResourceData Find(string memoryId)
        {
            PrototypeRoomDatabase db = ProtoServices.Database;
            return db != null ? db.FindMemory(memoryId) : null;
        }

        public bool IsAvailable(string memoryId)
        {
            return string.IsNullOrEmpty(MissingReason(memoryId));
        }

        /// <summary>Returns an empty string when available, otherwise the human readable blocker.</summary>
        public string MissingReason(string memoryId)
        {
            MemoryResourceData m = Find(memoryId);
            if (m == null) return "记忆资源不存在";
            PrototypeGameState state = ProtoServices.State;
            if (state == null) return "游戏状态未初始化";

            if (m.requiredEntryIds != null)
            {
                for (int i = 0; i < m.requiredEntryIds.Count; i++)
                {
                    if (!state.IsInvestigated(m.requiredEntryIds[i]))
                    {
                        InteractionEntryData e = ProtoServices.Database.FindEntry(m.requiredEntryIds[i]);
                        return "需要先调查：" + (e != null ? e.displayName : m.requiredEntryIds[i]);
                    }
                }
            }

            if (m.requiredItemIds != null)
            {
                for (int i = 0; i < m.requiredItemIds.Count; i++)
                {
                    if (!state.HasItem(m.requiredItemIds[i]))
                    {
                        ItemData item = ProtoServices.Database.FindItem(m.requiredItemIds[i]);
                        return "需要先获得：" + (item != null ? item.displayName : m.requiredItemIds[i]);
                    }
                }
            }

            if (m.requiredClueIds != null)
            {
                for (int i = 0; i < m.requiredClueIds.Count; i++)
                {
                    if (!state.HasClue(m.requiredClueIds[i])) return "缺少线索：" + m.requiredClueIds[i];
                }
            }

            return "";
        }

        /// <summary>Memory shown as an extra entry on a specific interactable (revisit flow).</summary>
        public MemoryResourceData FindForAnchor(string entryId)
        {
            if (string.IsNullOrEmpty(entryId)) return null;
            PrototypeGameState state = ProtoServices.State;
            if (state == null) return null;

            IReadOnlyList<MemoryResourceData> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                MemoryResourceData m = all[i];
                if (m == null) continue;
                if (m.anchorEntryId != entryId) continue;
                if (state.HasViewedMemory(m.id)) continue;
                if (!IsAvailable(m.id)) continue;
                return m;
            }
            return null;
        }

        /// <summary>Opens the memory: subtitle + journal clue. Only called after validation.</summary>
        public bool Play(string memoryId)
        {
            MemoryResourceData m = Find(memoryId);
            if (m == null) return false;
            if (!IsAvailable(memoryId)) return false;

            ProtoGameStateMarkViewed(m);
            return true;
        }

        private void ProtoGameStateMarkViewed(MemoryResourceData m)
        {
            PrototypeGameState state = ProtoServices.State;
            state.MarkMemoryViewed(m.id);
            state.AddClue("clue_" + m.id, m.text);
            state.SetLastAction("view_memory:" + m.id);

            string suffix = m.fictionalTestContent ? "\n\n（虚构测试记忆，不属于《呼啸山庄》原著）" : "";
            ProtoServices.UI?.ShowSubtitle(m.title, m.text + suffix, 12f);
            ProtoServices.UI?.ShowToast("调查笔记已更新");
            ProtoServices.Events?.Evaluate();
        }
    }
}
