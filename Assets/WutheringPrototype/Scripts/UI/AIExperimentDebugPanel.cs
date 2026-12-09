using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace WutheringPrototype
{
    /// <summary>
    /// Developer-only overlay (F9). Shows what the player asked, what state was sent,
    /// what the AI suggested and whether Unity accepted or rejected each action.
    /// Kept apart from the player facing UI on purpose.
    /// </summary>
    public class AIExperimentDebugPanel : MonoBehaviour
    {
        public bool visibleOnStart = false;
        public Key toggleKey = Key.F9;

        private GameObject root;
        private Text body;
        private Font font;
        private float refreshTimer;

        private void Start()
        {
            Build();
            // Test scene: show it by default so the experiment is inspectable; F9 hides it.
            root.SetActive(true);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb[toggleKey].wasPressedThisFrame)
            {
                root.SetActive(!root.activeSelf);
            }

            if (!root.activeSelf) return;

            refreshTimer -= Time.deltaTime;
            if (refreshTimer > 0f) return;
            refreshTimer = 0.3f;
            Refresh();
        }

        public void Toggle()
        {
            if (root != null) root.SetActive(!root.activeSelf);
        }

        private void Refresh()
        {
            var sb = new StringBuilder();
            AIDialogueService ai = ProtoServices.AI;
            AIActionDispatcher dispatcher = ProtoServices.Dispatcher;

            sb.AppendLine("<b>AI 空间联动 · 调试</b>");
            sb.AppendLine("模式: " + (ai != null ? ai.ProviderName : "-") +
                          "　会话: " + Short(ai != null ? ai.ConversationId : "", 14));
            sb.AppendLine("调度: " + (ai != null ? ai.LastIntent : "-") +
                          "（" + (ai != null ? ai.LastRouteSource : "-") + "）　"
                          + (ProtoServices.Router != null ? "router=" + ProtoServices.Router.LastSource : ""));
            sb.AppendLine("问题: " + (ai != null && !string.IsNullOrEmpty(ai.LastQuestion) ? ai.LastQuestion : "（尚未提问）"));
            sb.AppendLine("状态: " + InvestigationContextBuilder.BuildSummary());
            sb.AppendLine();

            if (dispatcher != null)
            {
                sb.AppendLine($"动作（接受 {dispatcher.AcceptedCount} / 拒绝 {dispatcher.RejectedCount}）来源: {dispatcher.LastSource}");
                var execs = dispatcher.LastExecutions;
                if (execs.Count == 0)
                {
                    sb.AppendLine("· 暂无");
                }
                else
                {
                    for (int i = 0; i < execs.Count; i++)
                    {
                        AIActionExecution e = execs[i];
                        string mark = e.accepted ? "<color=#88E08C>✔</color>" : "<color=#FF8080>✘</color>";
                        sb.Append("· ").Append(mark).Append(' ').Append(e.type).Append(" → ").Append(e.targetId);
                        sb.AppendLine(e.accepted ? "　" + e.result : "　拒绝: " + e.reason);
                    }
                }
            }

            sb.AppendLine();
            sb.AppendLine("上下文: " + Short(ai != null ? ai.LastContextJson : "", 260));

            if (body != null) body.text = sb.ToString();
        }

        private static string Short(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "（空）";
            string one = s.Replace("\r", " ").Replace("\n", " ");
            return one.Length <= max ? one : one.Substring(0, max) + "…";
        }

        private void Build()
        {
            font = LoadFont(15);

            var canvasGo = new GameObject("AIDebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(canvasGo.transform, false);
            var rect = panelGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(20f, 84f);
            rect.sizeDelta = new Vector2(760f, 300f);
            var img = panelGo.GetComponent<Image>();
            img.color = new Color(0.03f, 0.04f, 0.06f, 0.92f);

            var textGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(panelGo.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 12f);
            textRect.offsetMax = new Vector2(-14f, -12f);

            body = textGo.GetComponent<Text>();
            body.font = font;
            body.fontSize = 15;
            body.color = new Color(0.88f, 0.90f, 0.94f);
            body.alignment = TextAnchor.UpperLeft;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Truncate;
            body.supportRichText = true;
            body.raycastTarget = false;

            root = panelGo;
            Refresh();
        }

        private static Font LoadFont(int size)
        {
            try
            {
                Font f = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "SimSun", "Consolas", "Arial" }, size);
                if (f != null) return f;
            }
            catch { }
            try { return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            return null;
        }
    }
}
