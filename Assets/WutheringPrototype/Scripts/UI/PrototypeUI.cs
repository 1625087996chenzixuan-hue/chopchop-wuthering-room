using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace WutheringPrototype
{
    /// <summary>
    /// All prototype UI is built in code so the scene stays a pure whitebox.
    /// Layout uses fixed anchors + CanvasScaler(1920x1080, match 0.5) so it adapts to 16:9 / 16:10.
    /// </summary>
    public class PrototypeUI : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.11f, 0.90f);
        private static readonly Color PanelColorSoft = new Color(0.12f, 0.13f, 0.16f, 0.82f);
        private static readonly Color AccentColor = new Color(0.95f, 0.78f, 0.42f, 1f);
        private static readonly Color BodyColor = new Color(0.93f, 0.93f, 0.95f, 1f);
        private static readonly Color DimColor = new Color(0.70f, 0.72f, 0.76f, 1f);

        private Font uiFont;

        private Text objectiveText;
        private Text promptText;
        private GameObject promptGo;
        private Text hintText;
        private Text toastText;
        private GameObject toastGo;
        private Coroutine toastRoutine;

        private GameObject subtitleGo;
        private Text subtitleTitle;
        private Text subtitleBody;
        private Coroutine subtitleRoutine;

        private GameObject inspectGo;
        private Text inspectTitle;
        private Text inspectBody;
        private Text inspectClue;
        private Button inspectPickupButton;
        private Button inspectMemoryButton;
        private string inspectMemoryId = "";
        private Interactable inspectTarget;
        private Text dialogueTitleRef;
        private string dialogueNpcLabel = "";
        private string dialogueModeLabel = "";
        private Button focusOfferButton;
        private string focusOfferEntryId = "";

        private GameObject journalGo;
        private Text journalTitle;
        private Text journalBody;
        private RectTransform journalContent;
        private Button notesTabButton;
        private Button bagTabButton;
        private int journalTab;

        private GameObject dialogueGo;
        private Text dialogueTitle;
        private Text dialogueStatus;
        private Text dialogueLog;
        private InputField dialogueInput;
        private Button dialogueSend;
        private ScrollRect dialogueScroll;
        private readonly StringBuilder dialogueBuilder = new StringBuilder();

        private Text focusHintText;
        private GameObject focusHintGo;
        private GameObject sideButtonsGo;
        private RectTransform dialogueContent;

        public bool JournalOpen => journalGo != null && journalGo.activeSelf;
        public bool DialogueIsOpen => dialogueGo != null && dialogueGo.activeSelf;
        public bool InspectOpen => inspectGo != null && inspectGo.activeSelf;
        public bool IsModalOpen => JournalOpen || DialogueIsOpen || InspectOpen;
        public bool BlocksCameraInput => IsModalOpen;

        private void Awake()
        {
            Build();
        }

        private void Start()
        {
            if (ProtoServices.State != null) ProtoServices.State.Changed += OnStateChanged;
            RefreshObjective();
            SetInteractionPrompt("");
            if (inspectGo != null) inspectGo.SetActive(false);
            if (journalGo != null) journalGo.SetActive(false);
            if (dialogueGo != null) dialogueGo.SetActive(false);
            if (subtitleGo != null) subtitleGo.SetActive(false);
            if (toastGo != null) toastGo.SetActive(false);
            SetFocusHint("");
        }

        private void OnDestroy()
        {
            if (ProtoServices.State != null) ProtoServices.State.Changed -= OnStateChanged;
        }

        private void OnStateChanged(string reason)
        {
            RefreshObjective();
            if (JournalOpen) RefreshJournal();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool typing = DialogueIsOpen && dialogueInput != null && dialogueInput.isFocused;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (DialogueIsOpen) ProtoServices.AI?.CloseDialogue();
                else if (InspectOpen) ProtoServices.Inspect?.Exit();
                else if (JournalOpen) HideJournal();
                return;
            }

            if (typing)
            {
                bool enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
                if (enter) SubmitDialogue();
                return;
            }

            if (kb.tabKey.wasPressedThisFrame)
            {
                ToggleJournal(0);
            }
            else if (kb.bKey.wasPressedThisFrame)
            {
                ToggleJournal(1);
            }
        }

        // ---------------------------------------------------------------- public API

        public void SetObjective(string text)
        {
            if (objectiveText != null) objectiveText.text = "当前目标：" + (string.IsNullOrEmpty(text) ? "（无）" : text);
        }

        public void SetInteractionPrompt(string text)
        {
            if (promptText == null) return;
            promptText.text = text ?? "";
            if (promptGo != null) promptGo.SetActive(!string.IsNullOrEmpty(text));
        }

        public void SetFocusHint(string text)
        {
            if (focusHintText == null) return;
            focusHintText.text = text ?? "";
            if (focusHintGo != null) focusHintGo.SetActive(!string.IsNullOrEmpty(text));
        }

        public void ShowToast(string message, float seconds = 2.4f)
        {
            if (toastGo == null) return;
            toastGo.SetActive(true);
            toastText.text = message;
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(HideAfter(toastGo, seconds));
        }

        public void ShowSubtitle(string title, string body, float seconds)
        {
            if (subtitleGo == null) return;
            subtitleTitle.text = string.IsNullOrEmpty(title) ? "记忆" : title;
            subtitleBody.text = body ?? "";
            subtitleGo.SetActive(true);
            if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
            subtitleRoutine = StartCoroutine(HideAfter(subtitleGo, seconds));
        }

        public void OpenInspect(Interactable target)
        {
            InteractionEntryData data = target != null ? target.Data : null;
            if (data == null)
            {
                ShowToast("这个物件还没有配置调查数据。");
                ProtoServices.Inspect?.Exit();
                return;
            }

            inspectTarget = target;
            inspectGo.SetActive(true);
            SetInteractionPrompt("");
            inspectTitle.text = data.displayName + " · 调查";
            inspectBody.text = data.description;
            inspectClue.text = string.IsNullOrEmpty(data.clueId) ? "（这里没有可记录的线索）" : "线索：" + data.clueText;

            bool isPickup = data.kind == InteractionKind.Pickup && !string.IsNullOrEmpty(data.grantedItemId);
            inspectPickupButton.gameObject.SetActive(isPickup);
            if (isPickup)
            {
                ItemData item = ProtoServices.Database != null ? ProtoServices.Database.FindItem(data.grantedItemId) : null;
                inspectPickupButton.GetComponentInChildren<Text>().text = "拾取 " + (item != null ? item.displayName : "道具");
            }

            MemoryResourceData memory = ProtoServices.Memories != null ? ProtoServices.Memories.FindForAnchor(data.id) : null;
            inspectMemoryId = memory != null ? memory.id : "";
            if (inspectMemoryButton != null)
            {
                inspectMemoryButton.gameObject.SetActive(memory != null);
                if (memory != null)
                {
                    inspectMemoryButton.GetComponentInChildren<Text>().text = "查看新的记忆关联";
                    inspectClue.text = (string.IsNullOrEmpty(inspectClue.text) ? "" : inspectClue.text + "\n") + "★ 发现新的记忆关联";
                }
            }

            ProtoServices.State?.MarkInvestigated(data.id);
            ProtoServices.State?.AddClue(data.clueId, data.clueText);
            ProtoServices.Events?.Evaluate();

            if (!string.IsNullOrEmpty(data.memoryText))
            {
                ShowSubtitle(data.displayName + " · 记忆片段", data.memoryText, 9f);
            }

            RefreshSideButtons();
        }

        public void CloseInspect()
        {
            if (inspectGo != null) inspectGo.SetActive(false);
            inspectTarget = null;
            inspectMemoryId = "";
            RefreshSideButtons();
        }

        private void OnMemoryClicked()
        {
            if (string.IsNullOrEmpty(inspectMemoryId)) return;
            bool played = ProtoServices.Memories != null && ProtoServices.Memories.Play(inspectMemoryId);
            if (!played)
            {
                ShowToast("这条记忆的前置条件还没满足");
                return;
            }
            ProtoServices.Inspect?.Exit();
        }

        private void RefreshSideButtons()
        {
            if (sideButtonsGo != null) sideButtonsGo.SetActive(!IsModalOpen);
        }

        public void ToggleJournal(int tab)
        {
            if (JournalOpen && journalTab == tab)
            {
                HideJournal();
                return;
            }
            ShowJournal(tab);
        }

        public void ShowJournal(int tab)
        {
            journalTab = tab;
            journalGo.SetActive(true);
            notesTabButton.image.color = tab == 0 ? AccentColor : PanelColorSoft;
            bagTabButton.image.color = tab == 1 ? AccentColor : PanelColorSoft;
            RefreshJournal();
            RefreshSideButtons();
        }

        public void HideJournal()
        {
            if (journalGo != null) journalGo.SetActive(false);
            RefreshSideButtons();
        }

        public void OpenDialogue(string npcName, string status)
        {
            dialogueGo.SetActive(true);
            dialogueBuilder.Clear();
            dialogueLog.text = "";
            dialogueNpcLabel = string.IsNullOrEmpty(npcName) ? "NPC" : npcName;
            dialogueModeLabel = ProtoServices.AI != null ? ProtoServices.AI.ProviderName : "";
            RefreshDialogueTitle();
            dialogueStatus.text = status ?? "";
            dialogueInput.text = "";
            dialogueInput.ActivateInputField();
            RefreshSideButtons();
        }

        /// <summary>Shows which backend is answering: Mock / Dify / HTTP.</summary>
        public void SetDialogueMode(string mode)
        {
            dialogueModeLabel = mode ?? "";
            RefreshDialogueTitle();
        }

        private void RefreshDialogueTitle()
        {
            if (dialogueTitleRef == null) return;
            dialogueTitleRef.text = "对话 · " + dialogueNpcLabel +
                                    (string.IsNullOrEmpty(dialogueModeLabel) ? "" : "　[ " + dialogueModeLabel + " ]");
        }

        /// <summary>AI 只给出"可以看什么"，是否移动镜头由玩家点击决定。</summary>
        public void ShowFocusOffer(string label, string entryId)
        {
            focusOfferEntryId = entryId ?? "";
            if (focusOfferButton == null) return;
            focusOfferButton.gameObject.SetActive(true);
            focusOfferButton.GetComponentInChildren<Text>().text = "查看相关物件：" + label;
        }

        public void HideFocusOffer()
        {
            focusOfferEntryId = "";
            if (focusOfferButton != null) focusOfferButton.gameObject.SetActive(false);
        }

        private void OnFocusOfferClicked()
        {
            if (string.IsNullOrEmpty(focusOfferEntryId)) return;
            bool ok = ProtoServices.Dispatcher != null && ProtoServices.Dispatcher.ExecuteFocusNow(focusOfferEntryId);
            if (!ok) ShowToast("当前无法查看该物件");
            HideFocusOffer();
        }

        public void CloseDialogue()
        {
            HideFocusOffer();
            if (dialogueGo != null) dialogueGo.SetActive(false);
            RefreshSideButtons();
        }

        public void AppendDialogueLine(string speaker, string text)
        {
            if (dialogueLog == null) return;
            dialogueBuilder.Append("<b>").Append(speaker).Append("</b>：").Append(text).AppendLine().AppendLine();
            dialogueLog.text = dialogueBuilder.ToString();

            Canvas.ForceUpdateCanvases();
            if (dialogueContent != null)
            {
                float h = Mathf.Max(390f, dialogueLog.preferredHeight + 28f);
                dialogueContent.sizeDelta = new Vector2(0f, h);
            }
            if (dialogueScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                dialogueScroll.verticalNormalizedPosition = 0f;
            }
        }

        public void SetDialogueStatus(string status)
        {
            if (dialogueStatus != null) dialogueStatus.text = status ?? "";
        }

        public void SetDialogueBusy(bool busy)
        {
            if (dialogueSend != null) dialogueSend.interactable = !busy;
            if (dialogueInput != null) dialogueInput.interactable = !busy;
        }

        public void FlashObjectById(string entryId)
        {
            StartCoroutine(FlashRoutine(entryId));
        }

        private IEnumerator FlashRoutine(string entryId)
        {
            Interactable[] all = Object.FindObjectsOfType<Interactable>();
            Interactable target = null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].entryId == entryId) { target = all[i]; break; }
            }
            if (target == null) yield break;

            for (int k = 0; k < 6; k++)
            {
                target.SetHighlight(k % 2 == 0);
                yield return new WaitForSeconds(0.18f);
            }
            if (ProtoServices.Interaction == null || ProtoServices.Interaction.Hovered != target)
            {
                target.SetHighlight(false);
            }
        }

        private void RefreshObjective()
        {
            if (ProtoServices.State != null) SetObjective(ProtoServices.State.Objective);
        }

        private void RefreshJournal()
        {
            if (journalBody == null || ProtoServices.State == null || ProtoServices.Database == null) return;

            PrototypeGameState s = ProtoServices.State;
            PrototypeRoomDatabase db = ProtoServices.Database;
            var sb = new StringBuilder();

            if (journalTab == 0)
            {
                journalTitle.text = "调查笔记";
                sb.AppendLine("<b>当前目标</b>");
                sb.AppendLine("· " + (string.IsNullOrEmpty(s.Objective) ? "（无）" : s.Objective));
                sb.AppendLine();
                sb.AppendLine("<b>已调查物件（" + s.Investigated.Count + "）</b>");
                if (s.Investigated.Count == 0) sb.AppendLine("· 暂无");
                for (int i = 0; i < s.Investigated.Count; i++)
                {
                    InteractionEntryData e = db.FindEntry(s.Investigated[i]);
                    sb.AppendLine("· " + (e != null ? e.displayName : s.Investigated[i]));
                }
                sb.AppendLine();
                sb.AppendLine("<b>已获得线索（" + s.Clues.Count + "）</b>");
                if (s.Clues.Count == 0) sb.AppendLine("· 暂无");
                for (int i = 0; i < s.Clues.Count; i++)
                {
                    string text = s.GetClueText(s.Clues[i]);
                    sb.AppendLine("· " + (string.IsNullOrEmpty(text) ? s.Clues[i] : text));
                }
                sb.AppendLine();
                sb.AppendLine("<b>最近事件</b>");
                sb.AppendLine("· " + (s.FiredEvents.Count == 0 ? "暂无" : string.Join("、", s.FiredEvents)));
            }
            else
            {
                journalTitle.text = "背包";
                var items = ProtoServices.Inventory != null ? ProtoServices.Inventory.ResolvedItems() : null;
                if (items == null || items.Count == 0)
                {
                    sb.AppendLine("背包是空的。");
                    sb.AppendLine();
                    sb.AppendLine("提示：调查桌上的笔记本可以拾取第一个道具。");
                }
                else
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        ItemData item = items[i];
                        sb.AppendLine("<b>" + item.iconGlyph + "  " + item.displayName + "</b>");
                        sb.AppendLine("    " + item.description);
                        sb.AppendLine();
                    }
                    sb.AppendLine("（道具会随调查进度加入，可作为对话上下文）");
                }
            }

            journalBody.text = sb.ToString();
            Canvas.ForceUpdateCanvases();
            float h = Mathf.Max(460f, journalBody.preferredHeight + 30f);
            if (journalContent != null) journalContent.sizeDelta = new Vector2(0f, h);
        }

        private void SubmitDialogue()
        {
            if (dialogueInput == null) return;
            string text = dialogueInput.text;
            dialogueInput.text = "";
            dialogueInput.ActivateInputField();
            ProtoServices.AI?.Send(text);
        }

        private IEnumerator HideAfter(GameObject go, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (go != null) go.SetActive(false);
        }

        // ---------------------------------------------------------------- construction

        private void Build()
        {
            uiFont = LoadFont(20);

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(transform, false);
            }

            var canvasGo = new GameObject("PrototypeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = canvasGo.transform;

            BuildObjective(root);
            BuildHints(root);
            BuildPrompt(root);
            BuildSideButtons(root);
            BuildToast(root);
            BuildSubtitle(root);
            BuildInspect(root);
            BuildJournal(root);
            BuildDialogue(root);
            BuildFocusHint(root);
        }

        private void BuildObjective(Transform root)
        {
            RectTransform panel = Panel("Objective", root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -24f), new Vector2(440f, 58f), PanelColorSoft);
            objectiveText = Label("ObjectiveText", panel, 21, TextAnchor.MiddleLeft, AccentColor,
                new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(408f, 44f));
            objectiveText.text = "当前目标：";
        }

        private void BuildHints(Transform root)
        {
            RectTransform panel = Panel("Hints", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(1200f, 54f), new Color(0.05f, 0.06f, 0.08f, 0.58f));
            hintText = Label("HintText", panel, 17, TextAnchor.MiddleCenter, DimColor,
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(1160f, 44f));
            hintText.text = "WASD 移动　·　按住右键拖动旋转镜头　·　滚轮缩放　·　左键调查　·　F 恢复默认镜头\nTab 调查笔记　·　B 背包　·　Esc 退出观察 / 对话";
        }

        private void BuildPrompt(Transform root)
        {
            RectTransform panel = Panel("InteractionPrompt", root, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 84f), new Vector2(540f, 52f), PanelColor);
            promptText = Label("PromptText", panel, 19, TextAnchor.MiddleRight, BodyColor,
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(504f, 40f));
            promptGo = panel.gameObject;
            promptGo.SetActive(false);
        }

        private void BuildSideButtons(Transform root)
        {
            RectTransform column = Panel("SideButtons", root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-24f, 40f), new Vector2(152f, 124f), new Color(0f, 0f, 0f, 0f));
            column.GetComponent<Image>().raycastTarget = false;
            sideButtonsGo = column.gameObject;

            CreateButton("NotesButton", column, "调查笔记\nTab", new Vector2(0f, 1f), new Vector2(0f, 0f),
                new Vector2(152f, 54f), () => ShowJournal(0));
            CreateButton("BagButton", column, "背包\nB", new Vector2(0f, 1f), new Vector2(0f, -62f),
                new Vector2(152f, 54f), () => ShowJournal(1));
        }

        private void BuildToast(Transform root)
        {
            RectTransform panel = Panel("Toast", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -100f), new Vector2(660f, 52f), new Color(0.16f, 0.13f, 0.08f, 0.94f));
            toastText = Label("ToastText", panel, 20, TextAnchor.MiddleCenter, AccentColor,
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(620f, 42f));
            toastGo = panel.gameObject;
        }

        private void BuildSubtitle(Transform root)
        {
            RectTransform panel = Panel("Subtitle", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 372f), new Vector2(1000f, 152f), new Color(0.04f, 0.05f, 0.07f, 0.95f));

            subtitleTitle = Label("SubtitleTitle", panel, 21, TextAnchor.UpperLeft, AccentColor,
                new Vector2(0f, 1f), new Vector2(24f, -14f), new Vector2(900f, 30f));
            subtitleBody = Label("SubtitleBody", panel, 19, TextAnchor.UpperLeft, BodyColor,
                new Vector2(0f, 1f), new Vector2(24f, -50f), new Vector2(940f, 86f));
            subtitleBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            subtitleBody.verticalOverflow = VerticalWrapMode.Truncate;

            subtitleGo = panel.gameObject;
        }

        private void BuildInspect(Transform root)
        {
            RectTransform panel = Panel("InspectPanel", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 96f), new Vector2(780f, 250f), PanelColor);

            inspectTitle = Label("InspectTitle", panel, 23, TextAnchor.UpperLeft, AccentColor,
                new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(640f, 32f));
            inspectBody = Label("InspectBody", panel, 19, TextAnchor.UpperLeft, BodyColor,
                new Vector2(0f, 1f), new Vector2(24f, -54f), new Vector2(716f, 86f));
            inspectBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            inspectBody.verticalOverflow = VerticalWrapMode.Truncate;

            inspectClue = Label("InspectClue", panel, 18, TextAnchor.LowerLeft, new Color(0.74f, 0.86f, 1f, 1f),
                new Vector2(0f, 0f), new Vector2(24f, 58f), new Vector2(660f, 40f));
            inspectClue.horizontalOverflow = HorizontalWrapMode.Wrap;
            inspectClue.verticalOverflow = VerticalWrapMode.Truncate;

            CreateButton("InspectClose", panel, "关闭 (Esc)", new Vector2(1f, 0f), new Vector2(-24f, 14f),
                new Vector2(150f, 40f), () => ProtoServices.Inspect?.Exit());

            CreateButton("InspectAsk", panel, "询问女管家", new Vector2(1f, 0f), new Vector2(-380f, 14f),
                new Vector2(170f, 40f), OnAskAiClicked);

            inspectPickupButton = CreateButton("InspectPickup", panel, "拾取", new Vector2(1f, 0f),
                new Vector2(-186f, 14f), new Vector2(180f, 40f), OnPickupClicked);

            inspectMemoryButton = CreateButton("InspectMemory", panel, "查看新的记忆关联", new Vector2(1f, 1f),
                new Vector2(-24f, -14f), new Vector2(200f, 36f), OnMemoryClicked);
            inspectMemoryButton.gameObject.SetActive(false);

            inspectGo = panel.gameObject;
        }

        private void OnPickupClicked()
        {
            if (inspectTarget != null) ProtoServices.Inventory?.Pickup(inspectTarget);
            ProtoServices.Inspect?.Exit();
        }

        private void OnAskAiClicked()
        {
            if (inspectTarget == null) return;
            string label = inspectTarget.DisplayName;

            Interactable npc = null;
            Interactable[] all = Object.FindObjectsOfType<Interactable>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].kind == InteractionKind.Npc) { npc = all[i]; break; }
            }

            ProtoServices.Inspect?.Exit();
            if (npc == null || ProtoServices.AI == null) return;

            ProtoServices.AI.OpenDialogue(npc);
            SetDialogueInputText($"关于「{label}」，你知道些什么？");
        }

        public void SetDialogueInputText(string text)
        {
            if (dialogueInput == null) return;
            dialogueInput.text = text ?? "";
            dialogueInput.ActivateInputField();
            dialogueInput.caretPosition = dialogueInput.text.Length;
        }

        private void BuildJournal(Transform root)
        {
            RectTransform panel = Panel("JournalPanel", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1000f, 640f), PanelColor);

            journalTitle = Label("JournalTitle", panel, 25, TextAnchor.UpperLeft, AccentColor,
                new Vector2(0f, 1f), new Vector2(28f, -18f), new Vector2(560f, 34f));

            notesTabButton = CreateButton("NotesTab", panel, "调查笔记", new Vector2(0f, 1f), new Vector2(28f, -62f),
                new Vector2(150f, 38f), () => ShowJournal(0));
            bagTabButton = CreateButton("BagTab", panel, "背包", new Vector2(0f, 1f), new Vector2(190f, -62f),
                new Vector2(120f, 38f), () => ShowJournal(1));
            CreateButton("JournalClose", panel, "关闭", new Vector2(1f, 1f), new Vector2(-28f, -62f),
                new Vector2(110f, 38f), HideJournal);

            RectTransform viewport = Panel("JournalViewport", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 26f), new Vector2(944f, 470f), new Color(0f, 0f, 0f, 0.28f));
            viewport.gameObject.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewport, false);
            journalContent = contentGo.GetComponent<RectTransform>();
            journalContent.anchorMin = new Vector2(0f, 1f);
            journalContent.anchorMax = new Vector2(1f, 1f);
            journalContent.pivot = new Vector2(0.5f, 1f);
            journalContent.anchoredPosition = Vector2.zero;
            journalContent.sizeDelta = new Vector2(0f, 470f);

            journalBody = Label("JournalBody", journalContent, 19, TextAnchor.UpperLeft, BodyColor,
                new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(896f, 1200f));
            journalBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            journalBody.verticalOverflow = VerticalWrapMode.Overflow;

            ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = journalContent;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            journalGo = panel.gameObject;
        }

        private void BuildDialogue(Transform root)
        {
            RectTransform panel = Panel("DialoguePanel", root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-24f, 0f), new Vector2(570f, 580f), PanelColor);

            dialogueTitle = Label("DialogueTitle", panel, 23, TextAnchor.UpperLeft, AccentColor,
                new Vector2(0f, 1f), new Vector2(22f, -16f), new Vector2(400f, 32f));
            dialogueTitleRef = dialogueTitle;

            CreateButton("DialogueClose", panel, "关闭", new Vector2(1f, 1f), new Vector2(-18f, -14f),
                new Vector2(92f, 34f), () => ProtoServices.AI?.CloseDialogue());

            dialogueStatus = Label("DialogueStatus", panel, 16, TextAnchor.UpperLeft, DimColor,
                new Vector2(0f, 1f), new Vector2(22f, -50f), new Vector2(500f, 24f));

            focusOfferButton = CreateButton("FocusOffer", panel, "查看相关物件", new Vector2(1f, 1f),
                new Vector2(-18f, -80f), new Vector2(300f, 32f), OnFocusOfferClicked);
            focusOfferButton.image.color = new Color(0.22f, 0.32f, 0.20f, 0.92f);
            focusOfferButton.gameObject.SetActive(false);

            RectTransform viewport = Panel("DialogueViewport", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 72f), new Vector2(526f, 390f), new Color(0f, 0f, 0f, 0.30f));
            viewport.gameObject.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewport, false);
            RectTransform content = contentGo.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 1200f);

            dialogueLog = Label("DialogueLog", content, 18, TextAnchor.UpperLeft, BodyColor,
                new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(498f, 1200f));
            dialogueLog.verticalOverflow = VerticalWrapMode.Overflow;

            dialogueScroll = viewport.gameObject.AddComponent<ScrollRect>();
            dialogueContent = content;
            dialogueScroll.content = content;
            dialogueScroll.viewport = viewport;
            dialogueScroll.horizontal = false;
            dialogueScroll.vertical = true;
            dialogueScroll.movementType = ScrollRect.MovementType.Clamped;
            dialogueScroll.scrollSensitivity = 28f;

            // Input field
            RectTransform inputBg = Panel("DialogueInput", panel, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(18f, 16f), new Vector2(410f, 44f), new Color(1f, 1f, 1f, 0.10f));

            Text inputText = CreateRawText("Text", inputBg, 19, TextAnchor.MiddleLeft, BodyColor);
            Text placeholder = CreateRawText("Placeholder", inputBg, 19, TextAnchor.MiddleLeft,
                new Color(0.72f, 0.74f, 0.78f, 0.55f));
            placeholder.text = "输入你的问题，回车发送…";

            dialogueInput = inputBg.gameObject.AddComponent<InputField>();
            dialogueInput.textComponent = inputText;
            dialogueInput.placeholder = placeholder;
            dialogueInput.targetGraphic = inputBg.GetComponent<Image>();
            dialogueInput.lineType = InputField.LineType.SingleLine;
            dialogueInput.characterLimit = 120;

            dialogueSend = CreateButton("DialogueSend", panel, "发送", new Vector2(1f, 0f),
                new Vector2(-18f, 16f), new Vector2(108f, 44f), SubmitDialogue);

            dialogueGo = panel.gameObject;
        }

        private void BuildFocusHint(Transform root)
        {
            RectTransform panel = Panel("FocusHint", root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -92f), new Vector2(420f, 40f), new Color(0.10f, 0.17f, 0.12f, 0.88f));
            focusHintText = Label("FocusHintText", panel, 17, TextAnchor.MiddleLeft,
                new Color(0.74f, 0.96f, 0.80f, 1f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(390f, 32f));
            focusHintGo = panel.gameObject;
        }

        // ---------------------------------------------------------------- helpers

        private static Font LoadFont(int size)
        {
            try
            {
                Font f = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "SimSun", "Segoe UI", "Arial" }, size);
                if (f != null) return f;
            }
            catch { /* fall through */ }

            try { return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            try { return Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return null;
        }

        /// <summary>Panel: anchor point, pivot = anchor, position offset, size.</summary>
        private RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot,
            Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = color.a > 0.02f;
            return rect;
        }

        private RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos,
            Vector2 size, Color color)
        {
            return Panel(name, parent, anchor, anchor, pos, size, color);
        }

        /// <summary>Text with explicit anchor/pivot/pos/size (no stretching math).</summary>
        private Text Label(string name, Transform parent, int fontSize, TextAnchor alignment, Color color,
            Vector2 anchor, Vector2 pos, Vector2 rectSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = rectSize;

            Text text = go.GetComponent<Text>();
            text.font = uiFont;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = true;
            return text;
        }

        private Text CreateRawText(string name, Transform parent, int size, TextAnchor alignment, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, 4f);
            rect.offsetMax = new Vector2(-12f, -4f);

            Text text = go.GetComponent<Text>();
            text.font = uiFont;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.supportRichText = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        /// <summary>Button: anchor point, pivot = anchor, position offset, size.</summary>
        private Button CreateButton(string name, Transform parent, string label, Vector2 anchor,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            Image img = go.GetComponent<Image>();
            img.color = PanelColorSoft;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = img;
            if (onClick != null) button.onClick.AddListener(onClick);

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            RectTransform textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(6f, 3f);
            textRect.offsetMax = new Vector2(-6f, -3f);

            Text text = textGo.GetComponent<Text>();
            text.font = uiFont;
            text.fontSize = 18;
            text.color = BodyColor;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = label;
            text.raycastTarget = false;

            return button;
        }
    }
}
