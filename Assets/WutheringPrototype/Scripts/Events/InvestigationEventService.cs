using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Conditions are evaluated against <see cref="PrototypeGameState"/> only.
    /// Ids come from the room database, never from GameObject names.
    /// </summary>
    public class InvestigationEventService : MonoBehaviour
    {
        public string lastFiredEventId = "";

        private bool evaluating;

        private void Start()
        {
            if (ProtoServices.State != null)
            {
                ProtoServices.State.Changed += OnStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (ProtoServices.State != null)
            {
                ProtoServices.State.Changed -= OnStateChanged;
            }
        }

        private void OnStateChanged(string reason)
        {
            if (reason == "init") return;
            Evaluate();
        }

        public void Evaluate()
        {
            if (evaluating) return;
            PrototypeRoomDatabase db = ProtoServices.Database;
            PrototypeGameState state = ProtoServices.State;
            if (db == null || state == null) return;

            evaluating = true;
            try
            {
                for (int i = 0; i < db.events.Count; i++)
                {
                    EventRuleData rule = db.events[i];
                    if (rule == null) continue;
                    if (rule.oneShot && state.HasFired(rule.id)) continue;
                    if (!IsSatisfied(rule, state)) continue;
                    Fire(rule, state);
                }
            }
            finally
            {
                evaluating = false;
            }
        }

        public static bool IsSatisfied(EventRuleData rule, PrototypeGameState state)
        {
            if (rule == null || state == null) return false;

            if (rule.requiredEntryIds != null)
            {
                for (int i = 0; i < rule.requiredEntryIds.Count; i++)
                {
                    if (!state.IsInvestigated(rule.requiredEntryIds[i])) return false;
                }
            }

            if (rule.requiredItemIds != null)
            {
                for (int i = 0; i < rule.requiredItemIds.Count; i++)
                {
                    if (!state.HasItem(rule.requiredItemIds[i])) return false;
                }
            }

            if (rule.requiredClueIds != null)
            {
                for (int i = 0; i < rule.requiredClueIds.Count; i++)
                {
                    if (!state.HasClue(rule.requiredClueIds[i])) return false;
                }
            }

            if (rule.requiredNpcTalks > 0 && state.NpcTalkCount < rule.requiredNpcTalks) return false;

            return true;
        }

        private void Fire(EventRuleData rule, PrototypeGameState state)
        {
            lastFiredEventId = rule.id;

            if (!string.IsNullOrEmpty(rule.completedObjective)) state.SetObjective(rule.completedObjective);
            if (!string.IsNullOrEmpty(rule.unlockedClueId)) state.AddClue(rule.unlockedClueId, rule.unlockedClueText);
            state.MarkEventFired(rule.id, rule.id);

            ProtoServices.UI?.ShowToast("已发现新的记忆线索");
            if (!string.IsNullOrEmpty(rule.memoryText) || !string.IsNullOrEmpty(rule.memoryTitle))
            {
                ProtoServices.UI?.ShowSubtitle(rule.memoryTitle, rule.memoryText, 10f);
            }

            Debug.Log($"[Prototype][Event] fired '{rule.id}' ({rule.displayName})");
        }
    }
}
