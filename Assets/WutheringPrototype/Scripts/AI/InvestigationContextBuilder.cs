using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Builds the structured investigation state that is handed to the AI.
    /// Everything here comes from the live Unity state; the AI never invents it.
    /// </summary>
    public static class InvestigationContextBuilder
    {
        public static AIContext Build()
        {
            var ctx = new AIContext();
            PrototypeGameState state = ProtoServices.State;
            PrototypeRoomDatabase db = ProtoServices.Database;
            if (state == null || db == null) return ctx;

            ctx.scene_id = db.sceneId;
            ctx.current_focus = state.CurrentFocusEntryId;
            ctx.current_objective = state.Objective;
            ctx.last_action = state.evidenceLastAction;
            ctx.npc_talk_count = state.NpcTalkCount;

            var observed = state.Investigated;
            for (int i = 0; i < observed.Count; i++) ctx.observed_objects.Add(observed[i]);

            var items = state.Items;
            for (int i = 0; i < items.Count; i++) ctx.inventory.Add(items[i]);

            var clues = state.Clues;
            for (int i = 0; i < clues.Count; i++) ctx.known_clues.Add(clues[i]);

            var viewed = state.ViewedMemories;
            for (int i = 0; i < viewed.Count; i++) ctx.viewed_memories.Add(viewed[i]);

            if (db.memories != null && ProtoServices.Memories != null)
            {
                for (int i = 0; i < db.memories.Count; i++)
                {
                    MemoryResourceData m = db.memories[i];
                    if (m == null) continue;
                    if (state.HasViewedMemory(m.id)) continue;
                    if (ProtoServices.Memories.IsAvailable(m.id)) ctx.available_memories.Add(m.id);
                }
            }

            return ctx;
        }

        public static string BuildJson(bool pretty = false)
        {
            return JsonUtility.ToJson(Build(), pretty);
        }

        /// <summary>Short human readable summary for the debug panel.</summary>
        public static string BuildSummary()
        {
            AIContext c = Build();
            return $"focus={c.current_focus}  observed={c.observed_objects.Count}  items={c.inventory.Count}  " +
                   $"clues={c.known_clues.Count}  memories={c.available_memories.Count}/{c.viewed_memories.Count}  " +
                   $"last={c.last_action}";
        }
    }
}
