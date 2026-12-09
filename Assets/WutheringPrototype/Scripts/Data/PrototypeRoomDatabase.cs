using System;
using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    public enum InteractionKind
    {
        Inspect = 0,
        Pickup = 1,
        Npc = 2,
        Decor = 3
    }

    [Serializable]
    public class InteractionEntryData
    {
        public string id = "entry_id";
        public string displayName = "物件";
        [TextArea(2, 6)] public string description = "";
        public InteractionKind kind = InteractionKind.Inspect;

        [Header("Clue")]
        public string clueId = "";
        [TextArea(2, 6)] public string clueText = "";

        [Header("Pickup")]
        public string grantedItemId = "";

        [Header("AI / Event")]
        public string memoryId = "";
        [TextArea(2, 6)] public string memoryText = "";
        public string aiFocusTag = "";
    }

    [Serializable]
    public class ItemData
    {
        public string id = "item_id";
        public string displayName = "道具";
        [TextArea(1, 4)] public string description = "";
        public string iconGlyph = "◈";
        public Color iconColor = Color.white;
        public bool usableInDialogue = true;
    }

    [Serializable]
    public class EventRuleData
    {
        public string id = "event_id";
        public string displayName = "事件";

        [Header("Conditions (all must be satisfied)")]
        public List<string> requiredEntryIds = new List<string>();
        public List<string> requiredItemIds = new List<string>();
        public List<string> requiredClueIds = new List<string>();
        public int requiredNpcTalks = 0;

        [Header("Effect")]
        public string completedObjective = "";
        public string memoryTitle = "";
        [TextArea(3, 8)] public string memoryText = "";
        public string unlockedClueId = "";
        [TextArea(1, 4)] public string unlockedClueText = "";
        public bool oneShot = true;
    }

    [Serializable]
    public class MemoryResourceData
    {
        public string id = "memory_id";
        public string displayName = "记忆";
        public string title = "";
        [TextArea(3, 8)] public string text = "";

        [Header("Where the entry appears")]
        public string anchorEntryId = "desk_main";

        [Header("Preconditions (all required)")]
        public List<string> requiredEntryIds = new List<string>();
        public List<string> requiredItemIds = new List<string>();
        public List<string> requiredClueIds = new List<string>();

        [Header("Label")]
        public bool fictionalTestContent = true;
    }

    [CreateAssetMenu(fileName = "RoomDatabase", menuName = "Wuthering/Prototype Room Database")]
    public class PrototypeRoomDatabase : ScriptableObject
    {
        public string sceneId = "room_wuthering_bedroom";
        public string openingObjective = "调查这间房间。";
        public List<string> controlHints = new List<string>();

        public List<InteractionEntryData> entries = new List<InteractionEntryData>();
        public List<ItemData> items = new List<ItemData>();
        public List<EventRuleData> events = new List<EventRuleData>();
        public List<MemoryResourceData> memories = new List<MemoryResourceData>();

        public InteractionEntryData FindEntry(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].id == id) return entries[i];
            }
            return null;
        }

        public ItemData FindItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].id == id) return items[i];
            }
            return null;
        }

        public MemoryResourceData FindMemory(string id)
        {
            if (string.IsNullOrEmpty(id) || memories == null) return null;
            for (int i = 0; i < memories.Count; i++)
            {
                if (memories[i] != null && memories[i].id == id) return memories[i];
            }
            return null;
        }
    }
}
