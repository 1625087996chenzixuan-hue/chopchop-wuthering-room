using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Offline provider: deterministic-ish Chinese replies that reference the live
    /// investigation state, so the whole dialogue loop can be verified without a backend.
    /// It also emits the same action suggestions a real model would.
    /// </summary>
    public class MockAIDialogueProvider : IAIDialogueProvider
    {
        public string Name => "Mock";

        public async Task<DialogueReply> SendAsync(DialogueRequest request, CancellationToken cancellationToken)
        {
            await Task.Delay(450, cancellationToken).ConfigureAwait(true);

            string q = request != null ? (request.question ?? "") : "";
            InvestigationSnapshot s = request != null ? request.investigation : new InvestigationSnapshot();
            int investigated = s != null ? s.investigatedEntries.Count : 0;
            bool hasNotebook = s != null && s.inventoryItems != null && s.inventoryItems.Contains("item_notebook");
            string objective = request != null ? request.objective : "";
            string focus = request != null ? request.focus_entry_id : "";

            var actions = new List<AIAction>();
            string reply;

            if (ContainsAny(q, "署名", "划掉", "不署名"))
            {
                reply = hasNotebook
                    ? "那封信的名字被划掉了好几次。你已经拿到了桌上的笔记本——翻到最后一页，再回去看看那张信纸。"
                    : "那封信的名字被划掉了好几次。桌上那本笔记本，也许记着同一个名字。";
                actions.Add(Focus("desk_note"));
            }
            else if (ContainsAny(q, "是谁", "谁写", "写信的人", "名字"))
            {
                reply = hasNotebook
                    ? "现在你手上的东西够了。回到书桌去看一眼——那张纸的划痕和笔记里的笔迹，应该能对上。"
                    : "现在还不好说。你得先找到能对照笔迹的东西，才能谈得上是「谁」。";
                actions.Add(SuggestMemory("memory_desk_revisit"));
            }
            else if (ContainsAny(q, "笔记", "本子", "notebook"))
            {
                reply = "我认得那本笔记本。它的主人习惯把不想让人看见的话写在最后几页。你已经拿到它了，对吗？";
                actions.Add(Focus("desk_note"));
            }
            else if (ContainsAny(q, "书桌", "桌子", "抽屉", "desk"))
            {
                reply = "那张书桌上还留着没写完的信。墨水已经干了，杯沿有一圈淡褐色的印子——像是有人在这里坐了整夜。";
                actions.Add(Focus("desk_main"));
            }
            else if (ContainsAny(q, "衣柜", "衣服", "wardrobe"))
            {
                reply = "衣柜里挂着的衣服并不属于住在这里的人。有几件尺码偏小，像是给一个孩子准备的。";
                actions.Add(Focus("wardrobe_main"));
            }
            else if (ContainsAny(q, "床", "睡", "梦", "bed"))
            {
                reply = "那张床很久没人睡过了，可枕头上有凹陷。夜里风大的时候，这间屋子会自己发出声音。";
            }
            else if (ContainsAny(q, "天气", "下雨吗", "冷", "今天"))
            {
                reply = "窗外的雨一直没停。屋里还算暖和，只是这栋房子总有些地方漏风。";
            }
            else if (ContainsAny(q, "你是谁", "身份"))
            {
                reply = "我在这里照看屋子。至于我是谁——等你把该看的东西都看过了，再问我一次吧。";
            }
            else if (ContainsAny(q, "记忆", "以前", "过去", "想起"))
            {
                reply = "记忆不会凭空回来。你手上的东西越多，能对上的地方就越多。";
            }
            else
            {
                reply = $"（Mock 回复）我听见了。你已经调查了 {investigated} 处，当前的目标是「{objective}」。"
                        + (string.IsNullOrEmpty(focus) ? "可以先去书桌那边看看。" : $"你正在看的是 {focus}，它也许还有别的用处。");
            }

            return new DialogueReply
            {
                reply = reply,
                focus_object = actions.Count > 0 && actions[0].ParsedType == AIActionType.FocusObject ? actions[0].target_id : "",
                actions = actions,
                conversationId = "mock-session"
            };
        }

        private static AIAction Focus(string id)
        {
            return new AIAction { type = "focus_object", target_id = id };
        }

        private static AIAction SuggestMemory(string id)
        {
            return new AIAction { type = "suggest_memory", target_id = id };
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Plain HTTP provider kept for compatibility with an external structured endpoint.
    /// It never talks to Dify directly.
    /// </summary>
    public class HttpAIDialogueProvider : IAIDialogueProvider
    {
        public string Name => "HTTP";

        private readonly string endpoint;
        private readonly float timeoutSeconds;

        public HttpAIDialogueProvider(string endpoint, float timeoutSeconds)
        {
            this.endpoint = endpoint;
            this.timeoutSeconds = timeoutSeconds;
        }

        public async Task<DialogueReply> SendAsync(DialogueRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(endpoint)) throw new InvalidOperationException("HTTP endpoint is not configured.");

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                linked.CancelAfter(TimeSpan.FromSeconds(Mathf.Max(3f, timeoutSeconds)));
                string json = JsonUtility.ToJson(request);

                using (var client = new System.Net.Http.HttpClient())
                using (var content = new System.Net.Http.StringContent(json, Encoding.UTF8, "application/json"))
                using (var response = await client.PostAsync(endpoint, content, linked.Token).ConfigureAwait(true))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(true);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body}");
                    }

                    var parsed = JsonUtility.FromJson<HttpDialogueResponse>(body);
                    if (parsed == null) throw new InvalidOperationException("Empty or malformed proxy response.");

                    var actions = new List<AIAction>();
                    if (!string.IsNullOrEmpty(parsed.focus_object))
                    {
                        actions.Add(new AIAction { type = "focus_object", target_id = parsed.focus_object });
                    }

                    return new DialogueReply
                    {
                        reply = parsed.reply,
                        focus_object = parsed.focus_object,
                        error = parsed.error,
                        actions = actions
                    };
                }
            }
        }
    }
}
