using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WutheringPrototype
{
    [Serializable]
    internal class DifyProxyRequest
    {
        public string provider = "ellen";
        public string query = "";
        public string conversation_id = "";
        public string user = "prototype_player";
        public DifyProxyInputs inputs = new DifyProxyInputs();
    }

    [Serializable]
    internal class DifyProxyInputs
    {
        public string context = "";
    }

    /// <summary>
    /// Talks to the local secure proxy, never to Dify directly.
    /// The proxy owns the API key; this client only knows a localhost URL.
    /// </summary>
    public class DifyDialogueProvider : IAIDialogueProvider
    {
        public string Name => displayName;

        private readonly string endpoint;
        private readonly float timeoutSeconds;
        private readonly string displayName;
        private readonly string appProvider;

        /// <summary>Dify conversation id kept for the whole session so the NPC remembers context.</summary>
        public string ConversationId { get; set; } = "";

        public DifyDialogueProvider(string endpoint, float timeoutSeconds, string appProvider = "ellen", string displayName = "Dify")
        {
            this.endpoint = endpoint;
            this.timeoutSeconds = timeoutSeconds;
            this.appProvider = appProvider;
            this.displayName = displayName;
        }

        public async Task<DialogueReply> SendAsync(DialogueRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(endpoint)) throw new InvalidOperationException("Dify proxy endpoint is not configured.");

            var payload = new DifyProxyRequest
            {
                provider = appProvider,
                query = request != null ? request.question : "",
                conversation_id = ConversationId ?? "",
                user = "prototype_player",
                inputs = new DifyProxyInputs { context = InvestigationContextBuilder.BuildJson() }
            };

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                linked.CancelAfter(TimeSpan.FromSeconds(Mathf.Max(3f, timeoutSeconds)));
                string json = JsonUtility.ToJson(payload);

                using (var client = new System.Net.Http.HttpClient())
                using (var content = new System.Net.Http.StringContent(json, Encoding.UTF8, "application/json"))
                using (var response = await client.PostAsync(endpoint, content, linked.Token).ConfigureAwait(true))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(true);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"Proxy HTTP {(int)response.StatusCode}: {body}");
                    }

                    var parsed = JsonUtility.FromJson<AIProxyReply>(body);
                    if (parsed == null) throw new InvalidOperationException("Empty or malformed proxy response.");

                    if (!string.IsNullOrEmpty(parsed.conversation_id)) ConversationId = parsed.conversation_id;

                    return new DialogueReply
                    {
                        reply = string.IsNullOrEmpty(parsed.reply) ? "（代理没有返回文本）" : parsed.reply,
                        conversationId = ConversationId,
                        intent = parsed.intent,
                        actions = parsed.actions != null ? parsed.actions : new System.Collections.Generic.List<AIAction>(),
                        error = parsed.error
                    };
                }
            }
        }
    }
}
