using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WutheringPrototype
{
    [Serializable]
    public class SceneRouteResult
    {
        public string intent = "";
        public string source = "";
        public List<AIAction> actions = new List<AIAction>();
        public string error = "";
    }

    /// <summary>
    /// Scheduling layer client. Separate from the character layer:
    /// Ellen talks, this only decides which registered scene resource to surface.
    /// Talks to the local proxy (/route); never to Dify directly.
    /// </summary>
    public class SceneRouterClient : MonoBehaviour
    {
        public string endpoint = "http://127.0.0.1:5199/route";
        public float timeoutSeconds = 45f;
        public bool allowLocalMockFallback = true;

        public string LastIntent { get; private set; } = "";
        public string LastSource { get; private set; } = "";
        public string LastError { get; private set; } = "";
        public SceneRouteResult LastResult { get; private set; }

        [Serializable]
        private class RouteRequest
        {
            public string query = "";
            public string state = "";
        }

        [Serializable]
        private class RouteResponse
        {
            public string intent = "";
            public string source = "";
            public string error = "";
            public List<AIAction> actions = new List<AIAction>();
        }

        public async Task<SceneRouteResult> RouteAsync(string query)
        {
            var request = new RouteRequest
            {
                query = query ?? "",
                state = InvestigationContextBuilder.BuildJson()
            };

            try
            {
                using (var cts = new CancellationTokenSource())
                {
                    cts.CancelAfter(TimeSpan.FromSeconds(Mathf.Max(5f, timeoutSeconds)));
                    string json = JsonUtility.ToJson(request);

                    using (var client = new System.Net.Http.HttpClient())
                    using (var content = new System.Net.Http.StringContent(json, Encoding.UTF8, "application/json"))
                    using (var response = await client.PostAsync(endpoint, content, cts.Token).ConfigureAwait(true))
                    {
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(true);
                        if (!response.IsSuccessStatusCode)
                        {
                            throw new InvalidOperationException($"router HTTP {(int)response.StatusCode}: {body}");
                        }

                        var parsed = JsonUtility.FromJson<RouteResponse>(body);
                        if (parsed == null) throw new InvalidOperationException("empty router response");

                        LastResult = new SceneRouteResult
                        {
                            intent = parsed.intent,
                            source = parsed.source,
                            actions = parsed.actions ?? new List<AIAction>(),
                            error = parsed.error
                        };
                        LastIntent = LastResult.intent;
                        LastSource = LastResult.source;
                        LastError = LastResult.error;
                        return LastResult;
                    }
                }
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogWarning("[SceneRouter] request failed: " + e.Message);
                if (!allowLocalMockFallback)
                {
                    LastResult = new SceneRouteResult { intent = "error", source = "offline", actions = new List<AIAction>() };
                    return LastResult;
                }
                LastResult = LocalMock(query);
                LastIntent = LastResult.intent;
                LastSource = LastResult.source;
                return LastResult;
            }
        }

        // ---- offline fallback: same semantics as the proxy's mock router ----

        private static readonly string[] NoteCues = { "笔记本", "笔记", "本子", "那本", "本册", "字迹", "页角", "翻到", "记下" };
        private static readonly string[] LetterCues = { "书桌", "桌子", "抽屉", "信纸", "那封信", "署名", "划掉" };
        private static readonly string[] WardrobeCues = { "衣柜", "衣橱", "衣服", "外套" };
        private static readonly string[] FollowUps = { "还有", "旁边", "相关", "关联", "值得", "能说明", "联系", "别的", "其他" };
        private static readonly string[] MemoryCues = { "名字", "谁写", "谁留", "身份", "重访", "再看一次", "记忆" };

        public SceneRouteResult LocalMock(string query)
        {
            string q = (query ?? "").Replace(" ", "");
            var result = new SceneRouteResult { source = "local-mock" };

            if (HasAny(q, "天气", "下雨吗", "你好", "你是谁", "吃了吗", "几点了"))
            {
                result.intent = "small_talk";
                result.actions.Add(new AIAction { type = "none", target_id = "" });
                return result;
            }

            PrototypeGameState state = ProtoServices.State;
            bool hasNotebook = state != null && state.HasItem("item_notebook");
            bool inspectedDesk = state != null && state.IsInvestigated("desk_main");
            bool inspectedNote = state != null && state.IsInvestigated("desk_note");

            if (HasAny(q, MemoryCues))
            {
                if (hasNotebook && inspectedDesk && inspectedNote)
                {
                    result.intent = "revisit_memory";
                    result.actions.Add(new AIAction { type = "offer_memory", target_id = "memory_desk_revisit" });
                }
                else
                {
                    result.intent = "insufficient_evidence";
                    result.actions.Add(new AIAction { type = "none", target_id = "" });
                }
                return result;
            }

            bool noteCue = HasAny(q, NoteCues);
            bool letterCue = HasAny(q, LetterCues);
            bool followUp = HasAny(q, FollowUps);

            if (noteCue || (followUp && letterCue))
            {
                result.intent = "focus_desk_note";
                result.actions.Add(new AIAction { type = "focus_object", target_id = "desk_note" });
            }
            else if (letterCue)
            {
                result.intent = "focus_desk_main";
                result.actions.Add(new AIAction { type = "focus_object", target_id = "desk_main" });
            }
            else if (HasAny(q, WardrobeCues))
            {
                result.intent = "focus_wardrobe_main";
                result.actions.Add(new AIAction { type = "focus_object", target_id = "wardrobe_main" });
            }
            else
            {
                result.intent = "none";
                result.actions.Add(new AIAction { type = "none", target_id = "" });
            }
            return result;
        }

        private static bool HasAny(string haystack, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }
}
