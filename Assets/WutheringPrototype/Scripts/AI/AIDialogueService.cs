using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Owns dialogue session lifecycle: session id, state snapshot, provider selection,
    /// cancellation, timeout, fallback, and whitelisted AI resource focus.
    /// </summary>
    public class AIDialogueService : MonoBehaviour
    {
        [Header("Provider")]
        public string providerMode = "mock";              // "mock" | "dify" | "http"
        public string httpEndpoint = "http://127.0.0.1:56789/mcp";
        public string difyEndpoint = "http://127.0.0.1:5199/chat";
        public float timeoutSeconds = 20f;

        [Header("Session")]
        public string npcDisplayName = "女管家";

        public bool DialogueOpen { get; private set; }
        public bool IsBusy { get; private set; }
        public string SessionId { get; private set; } = "";
        public string StatusText { get; private set; } = "";
        public string ProviderName => provider != null ? provider.Name : "(none)";
        public Interactable CurrentNpc { get; private set; }

        /// <summary>Debug surface for the experiment panel.</summary>
        public string LastQuestion { get; private set; } = "";
        public string LastContextJson { get; private set; } = "";
        public string ConversationId { get; private set; } = "";
        public string LastIntent { get; private set; } = "";
        public string LastRouteSource { get; private set; } = "";

        private IAIDialogueProvider provider;
        private CancellationTokenSource requestCts;
        private readonly List<(string speaker, string text)> transcript = new List<(string, string)>();

        public IReadOnlyList<(string speaker, string text)> Transcript => transcript;

        private void Awake()
        {
            BuildProvider();
        }

        public void BuildProvider()
        {
            string mode = (providerMode ?? "mock").Trim().ToLowerInvariant();
            if (mode == "eileen")
            {
                // 新测试女管家：自带 game_state 输入与结构化动作输出
                provider = new DifyDialogueProvider(difyEndpoint, Mathf.Max(timeoutSeconds, 45f), "eileen", "艾琳");
            }
            else if (mode == "dify")
            {
                // 真实 LLM 往返通常 10~30s，Dify 模式给足超时，避免被本地 20s 掐断
                provider = new DifyDialogueProvider(difyEndpoint, Mathf.Max(timeoutSeconds, 45f));
            }
            else if (mode == "http")
            {
                provider = new HttpAIDialogueProvider(httpEndpoint, timeoutSeconds);
            }
            else
            {
                provider = new MockAIDialogueProvider();
            }
            StatusText = $"就绪（{ProviderName} 模式）";
        }

        public void SetProviderMode(string mode)
        {
            providerMode = mode;
            BuildProvider();
            ProtoServices.UI?.SetDialogueStatus(StatusText);
            ProtoServices.UI?.SetDialogueMode(ProviderName);
        }

        public void OpenDialogue(Interactable npc)
        {
            CurrentNpc = npc;
            DialogueOpen = true;
            SessionId = Guid.NewGuid().ToString("N");
            transcript.Clear();
            ProtoServices.UI?.OpenDialogue(npcDisplayName, StatusText);
            ProtoServices.UI?.AppendDialogueLine(npcDisplayName, "你来了。这间屋子里有些东西，值得你仔细看看。");
        }

        public void CloseDialogue()
        {
            Cancel();
            DialogueOpen = false;
            CurrentNpc = null;
            ProtoServices.UI?.CloseDialogue();
        }

        public void Cancel()
        {
            try { requestCts?.Cancel(); } catch { /* ignore */ }
        }

        public DialogueRequest BuildRequest(string question)
        {
            PrototypeGameState state = ProtoServices.State;
            InvestigationSnapshot snapshot = state != null ? state.BuildSnapshot() : new InvestigationSnapshot();

            return new DialogueRequest
            {
                session_id = SessionId,
                question = question,
                scene_id = snapshot.sceneId,
                focus_entry_id = snapshot.currentFocusEntryId,
                objective = snapshot.objective,
                npc_entry_id = CurrentNpc != null ? CurrentNpc.entryId : "",
                investigation = snapshot
            };
        }

        /// <summary>Used by the UI send button and by the automated probe.</summary>
        public async void Send(string question)
        {
            if (!DialogueOpen || IsBusy) return;
            string q = (question ?? "").Trim();
            if (q.Length == 0) return;

            IsBusy = true;
            requestCts = new CancellationTokenSource();
            LastQuestion = q;
            LastContextJson = InvestigationContextBuilder.BuildJson(true);
            transcript.Add(("你", q));
            ProtoServices.UI?.AppendDialogueLine("你", q);
            ProtoServices.UI?.SetDialogueStatus("正在思考…");
            ProtoServices.UI?.SetDialogueBusy(true);

            DialogueRequest request = BuildRequest(q);

            try
            {
                DialogueReply reply = await provider.SendAsync(request, requestCts.Token);
                HandleReply(reply);

                bool combined = (providerMode ?? "").Trim().ToLowerInvariant() == "eileen";
                if (combined)
                {
                    // 艾琳应用自带调度层：直接用返回里的 intent，不再额外跑 Scene Router
                    LastIntent = string.IsNullOrEmpty(reply.intent) ? "eileen" : reply.intent;
                    LastRouteSource = "dify-eileen";
                    ProtoServices.UI?.SetDialogueStatus($"调度：{LastIntent}（艾琳）");
                }
                else
                {
                    await RouteAfterReply(q);
                }
            }
            catch (OperationCanceledException)
            {
                ProtoServices.UI?.SetDialogueStatus("请求已取消或超时，请重试。");
                Debug.LogWarning("[Prototype][AI] request cancelled/timed out");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Prototype][AI] provider failed: " + ex.Message);
                ProtoServices.UI?.SetDialogueStatus("网络不可用，已回退到本地模拟回复。");
                HandleReply(BuildFallbackReply(q, ex.Message));
            }
            finally
            {
                IsBusy = false;
                ProtoServices.UI?.SetDialogueBusy(false);
                if (requestCts != null)
                {
                    requestCts.Dispose();
                    requestCts = null;
                }
            }
        }

        private async Task RouteAfterReply(string question)
        {
            SceneRouterClient router = ProtoServices.Router;
            if (router == null) return;

            SceneRouteResult route = await router.RouteAsync(question);
            LastIntent = route != null ? route.intent : "";
            LastRouteSource = route != null ? route.source : "";

            if (route == null || route.actions == null || route.actions.Count == 0)
            {
                ProtoServices.UI?.SetDialogueStatus($"调度：{LastIntent}（{LastRouteSource}）· 无场景动作");
                return;
            }

            List<AIActionExecution> execs = ProtoServices.Dispatcher != null
                ? ProtoServices.Dispatcher.Dispatch(route.actions, "scene_router")
                : new List<AIActionExecution>();

            int rejected = 0;
            for (int i = 0; i < execs.Count; i++) if (!execs[i].accepted) rejected++;

            string suffix = rejected > 0 ? $"，{rejected} 项被拒绝" : "";
            ProtoServices.UI?.SetDialogueStatus($"调度：{LastIntent}（{LastRouteSource}）{suffix}");
        }

        private void HandleReply(DialogueReply reply)
        {
            if (reply == null)
            {
                ProtoServices.UI?.SetDialogueStatus("未收到有效回复。");
                return;
            }

            if (!string.IsNullOrEmpty(reply.conversationId)) ConversationId = reply.conversationId;

            string text = string.IsNullOrEmpty(reply.reply) ? "（无回复内容）" : reply.reply;
            transcript.Add((npcDisplayName, text));
            ProtoServices.UI?.AppendDialogueLine(npcDisplayName, text);

            // AI only *suggests*; the dispatcher validates and executes.
            List<AIActionExecution> execs = ProtoServices.Dispatcher != null
                ? ProtoServices.Dispatcher.Dispatch(reply.actions, "ai_reply")
                : new List<AIActionExecution>();

            int accepted = 0;
            int rejected = 0;
            for (int i = 0; i < execs.Count; i++)
            {
                if (execs[i].accepted) accepted++;
                else rejected++;
            }

            string suffix = rejected > 0 ? $"，{rejected} 项动作被拒绝" : "";
            ProtoServices.UI?.SetDialogueStatus($"已回复（{ProviderName}" + (reply.fromFallback ? "/回退" : "") + suffix + "）");

            ApplyFocusResource(reply.focus_object);

            ProtoServices.State?.RecordNpcTalk();
            ProtoServices.Events?.Evaluate();
        }

        /// <summary>
        /// AI may only point at ids that exist in the database AND that the player has
        /// already investigated. Anything else is ignored.
        /// </summary>
        public bool ApplyFocusResource(string focusId)
        {
            if (string.IsNullOrEmpty(focusId))
            {
                ProtoServices.UI?.SetFocusHint("");
                return false;
            }

            InteractionEntryData entry = ProtoServices.Database != null
                ? ProtoServices.Database.FindEntry(focusId)
                : null;

            if (entry == null)
            {
                ProtoServices.UI?.SetDialogueStatus($"AI 返回的资源 {focusId} 不在白名单内，已忽略。");
                return false;
            }

            if (ProtoServices.State == null || !ProtoServices.State.IsInvestigated(entry.id))
            {
                ProtoServices.UI?.SetDialogueStatus($"资源 {entry.displayName} 尚未解锁，AI 提示被忽略。");
                return false;
            }

            ProtoServices.UI?.SetFocusHint($"AI 指向：{entry.displayName}");
            ProtoServices.UI?.FlashObjectById(entry.id);
            return true;
        }

        private DialogueReply BuildFallbackReply(string question, string reason)
        {
            return new DialogueReply
            {
                reply = $"（离线模拟）我没能连上对话服务（{reason}）。不过关于「{question}」，你可以先看看书桌和那本笔记本。",
                focus_object = "desk_main",
                fromFallback = true
            };
        }

        /// <summary>Structured investigation state for the AI layer / export.</summary>
        public string BuildStateJson()
        {
            return ProtoServices.State != null ? ProtoServices.State.ExportJson() : "{}";
        }
    }
}
