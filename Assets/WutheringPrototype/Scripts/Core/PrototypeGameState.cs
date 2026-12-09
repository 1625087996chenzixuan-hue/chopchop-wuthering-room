using System;
using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    [Serializable]
    public class InvestigationSnapshot
    {
        public string sceneId = "";
        public string objective = "";
        public string currentFocusEntryId = "";
        public string lastMemoryId = "";
        public int npcTalkCount = 0;
        public List<string> investigatedEntries = new List<string>();
        public List<string> discoveredClues = new List<string>();
        public List<string> inventoryItems = new List<string>();
        public List<string> firedEvents = new List<string>();
        public List<string> viewedMemories = new List<string>();
    }

    [Serializable]
    public class JournalExport
    {
        public string exportedAtUtc = "";
        public InvestigationSnapshot investigation = new InvestigationSnapshot();
    }

    /// <summary>
    /// Single source of truth for the prototype run. Pure data, no UI concerns.
    /// </summary>
    public class PrototypeGameState : MonoBehaviour
    {
        public static PrototypeGameState Instance;

        public PrototypeRoomDatabase database;

        private readonly List<string> investigated = new List<string>();
        private readonly List<string> clues = new List<string>();
        private readonly List<string> items = new List<string>();
        private readonly List<string> firedEvents = new List<string>();
        private readonly List<string> viewedMemories = new List<string>();
        private readonly Dictionary<string, string> clueTexts = new Dictionary<string, string>();

        private string objective = "";
        private string currentFocusEntryId = "";
        private string lastMemoryId = "";
        private int npcTalkCount;

        /// <summary>Raised with a short reason tag whenever state changes.</summary>
        public event Action<string> Changed;

        public int NpcTalkCount => npcTalkCount;
        public string Objective => objective;
        public string CurrentFocusEntryId => currentFocusEntryId;
        public string LastMemoryId => lastMemoryId;
        public IReadOnlyList<string> Investigated => investigated;
        public IReadOnlyList<string> Clues => clues;
        public IReadOnlyList<string> Items => items;
        public IReadOnlyList<string> FiredEvents => firedEvents;
        public IReadOnlyList<string> ViewedMemories => viewedMemories;

        private void Awake()
        {
            Instance = this;
        }

        public void Init(PrototypeRoomDatabase db)
        {
            database = db;
            objective = db != null ? db.openingObjective : "";
            investigated.Clear();
            clues.Clear();
            items.Clear();
            firedEvents.Clear();
            evidenceLastAction = "";
            clueTexts.Clear();
            npcTalkCount = 0;
            currentFocusEntryId = "";
            lastMemoryId = "";
            Raise("init");
        }

        public bool IsInvestigated(string entryId)
        {
            return !string.IsNullOrEmpty(entryId) && investigated.Contains(entryId);
        }

        public bool HasClue(string clueId)
        {
            return !string.IsNullOrEmpty(clueId) && clues.Contains(clueId);
        }

        public bool HasItem(string itemId)
        {
            return !string.IsNullOrEmpty(itemId) && items.Contains(itemId);
        }

        public bool HasFired(string eventId)
        {
            return !string.IsNullOrEmpty(eventId) && firedEvents.Contains(eventId);
        }

        /// <summary>Last gameplay interaction tag, used as AI context (inspect / pickup / ...).</summary>
        public string evidenceLastAction = "";

        public void SetLastAction(string action)
        {
            evidenceLastAction = action ?? "";
            Raise("action");
        }

        public bool HasViewedMemory(string memoryId)
        {
            return !string.IsNullOrEmpty(memoryId) && viewedMemories.Contains(memoryId);
        }

        public void MarkMemoryViewed(string memoryId)
        {
            if (string.IsNullOrEmpty(memoryId) || viewedMemories.Contains(memoryId)) return;
            viewedMemories.Add(memoryId);
            Raise("memory");
        }

        public string GetClueText(string clueId)
        {
            return clueTexts.TryGetValue(clueId ?? "", out var t) ? t : "";
        }

        public void MarkInvestigated(string entryId)
        {
            if (string.IsNullOrEmpty(entryId) || investigated.Contains(entryId)) return;
            investigated.Add(entryId);
            Raise("investigate");
        }

        public void AddClue(string clueId, string text)
        {
            if (string.IsNullOrEmpty(clueId)) return;
            if (!clueTexts.ContainsKey(clueId)) clueTexts[clueId] = text ?? "";
            if (clues.Contains(clueId)) return;
            clues.Add(clueId);
            Raise("clue");
        }

        public void AddItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || items.Contains(itemId)) return;
            items.Add(itemId);
            Raise("item");
        }

        public void SetObjective(string newObjective)
        {
            if (string.IsNullOrEmpty(newObjective)) return;
            objective = newObjective;
            Raise("objective");
        }

        public void SetFocus(string entryId)
        {
            if (currentFocusEntryId == entryId) return;
            currentFocusEntryId = entryId ?? "";
            Raise("focus");
        }

        public void RecordNpcTalk()
        {
            npcTalkCount++;
            Raise("npc");
        }

        public void MarkEventFired(string eventId, string memoryId)
        {
            if (!string.IsNullOrEmpty(eventId) && !firedEvents.Contains(eventId)) firedEvents.Add(eventId);
            if (!string.IsNullOrEmpty(memoryId)) lastMemoryId = memoryId;
            Raise("event");
        }

        public InvestigationSnapshot BuildSnapshot()
        {
            var snap = new InvestigationSnapshot
            {
                sceneId = database != null ? database.sceneId : "",
                objective = objective,
                currentFocusEntryId = currentFocusEntryId,
                lastMemoryId = lastMemoryId,
                npcTalkCount = npcTalkCount
            };
            snap.investigatedEntries.AddRange(investigated);
            snap.discoveredClues.AddRange(clues);
            snap.inventoryItems.AddRange(items);
            snap.firedEvents.AddRange(firedEvents);
            snap.viewedMemories.AddRange(viewedMemories);
            return snap;
        }

        public string ExportJson(bool pretty = true)
        {
            var payload = new JournalExport
            {
                exportedAtUtc = DateTime.UtcNow.ToString("o"),
                investigation = BuildSnapshot()
            };
            return JsonUtility.ToJson(payload, pretty);
        }

        private void Raise(string reason)
        {
            Changed?.Invoke(reason);
        }
    }
}
