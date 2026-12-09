using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WutheringPrototype
{
    [Serializable]
    public class DialogueRequest
    {
        public string session_id = "";
        public string question = "";
        public string scene_id = "";
        public string focus_entry_id = "";
        public string objective = "";
        public string npc_entry_id = "";
        public InvestigationSnapshot investigation = new InvestigationSnapshot();
    }

    [Serializable]
    public class DialogueReply
    {
        public string reply = "";
        public string focus_object = "";
        public string error = "";
        public bool fromFallback = false;
        public string conversationId = "";
        public string intent = "";
        public List<AIAction> actions = new List<AIAction>();
    }

    /// <summary>
    /// Provider abstraction so the prototype can run on Mock today and on a
    /// Unity -> local secure proxy -> Dify chain later. No API key ever lives here.
    /// </summary>
    public interface IAIDialogueProvider
    {
        string Name { get; }
        Task<DialogueReply> SendAsync(DialogueRequest request, CancellationToken cancellationToken);
    }

    [Serializable]
    internal class HttpDialogueResponse
    {
        public string reply = "";
        public string focus_object = "";
        public string error = "";
    }
}
