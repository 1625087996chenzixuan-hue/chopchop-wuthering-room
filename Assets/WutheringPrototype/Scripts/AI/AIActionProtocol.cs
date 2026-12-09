using System;
using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Actions the AI is allowed to *suggest*. Unity decides whether they run.
    /// The AI never gets to name GameObjects, scripts or world positions.
    /// </summary>
    public enum AIActionType
    {
        None = 0,
        FocusObject = 1,
        OfferMemory = 2
    }

    [Serializable]
    public class AIAction
    {
        public string type = "none";
        public string target_id = "";
        public string reason = "";

        public AIActionType ParsedType
        {
            get
            {
                switch ((type ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "focus_object": return AIActionType.FocusObject;
                    case "offer_memory": return AIActionType.OfferMemory;
                    case "suggest_memory": return AIActionType.OfferMemory; // 兼容旧协议
                    default: return AIActionType.None;
                }
            }
        }
    }

    [Serializable]
    public class AIActionExecution
    {
        public string type = "";
        public string targetId = "";
        public bool accepted;
        public string result = "";
        public string reason = "";
    }

    /// <summary>What the proxy returns to Unity (its own contract, not Dify's native format).</summary>
    [Serializable]
    public class AIProxyReply
    {
        public string reply = "";
        public string intent = "";
        public string conversation_id = "";
        public string error = "";
        public List<AIAction> actions = new List<AIAction>();
    }

    /// <summary>Structured investigation state handed to the AI (Unity is the source of truth).</summary>
    [Serializable]
    public class AIContext
    {
        public string scene_id = "";
        public string current_focus = "";
        public string current_objective = "";
        public string last_action = "";
        public List<string> observed_objects = new List<string>();
        public List<string> inventory = new List<string>();
        public List<string> known_clues = new List<string>();
        public List<string> available_memories = new List<string>();
        public List<string> viewed_memories = new List<string>();
        public int npc_talk_count = 0;
    }
}
