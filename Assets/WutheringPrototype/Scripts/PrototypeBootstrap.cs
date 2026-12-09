using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WutheringPrototype
{
    /// <summary>
    /// Wires every prototype service together at scene start and owns the debug hotkeys.
    /// </summary>
    public class PrototypeBootstrap : MonoBehaviour
    {
        public PrototypeRoomDatabase database;
        public PrototypeGameState state;
        public PrototypeUI ui;
        public InteractionService interaction;
        public InspectModeController inspect;
        public OrbitCameraRig cameraRig;
        public AIDialogueService ai;
        public InvestigationEventService events;
        public InventoryService inventory;
        public ExplorationPlayer player;
        public Camera mainCamera;
        public AIActionDispatcher dispatcher;
        public MemoryResourceRegistry memories;
        public SceneRouterClient router;

        public bool showIntroOnStart = true;

        [Header("AI 实验：进入场景时使用的对话通道")]
        [Tooltip("mock / eileen / dify / http；eileen = Dify《艾琳｜记忆房间测试 NPC》")]
        public string defaultProviderMode = "eileen";

        private void Awake()
        {
            ProtoServices.Reset();
            ProtoServices.Database = database;
            ProtoServices.State = state;
            ProtoServices.UI = ui;
            ProtoServices.Interaction = interaction;
            ProtoServices.Inspect = inspect;
            ProtoServices.CameraRig = cameraRig;
            ProtoServices.AI = ai;
            ProtoServices.Events = events;
            ProtoServices.Inventory = inventory;
            ProtoServices.Player = player;

            if (dispatcher == null) dispatcher = gameObject.GetComponent<AIActionDispatcher>();
            if (dispatcher == null) dispatcher = gameObject.AddComponent<AIActionDispatcher>();
            ProtoServices.Dispatcher = dispatcher;

            if (memories == null) memories = gameObject.GetComponent<MemoryResourceRegistry>();
            if (memories == null) memories = gameObject.AddComponent<MemoryResourceRegistry>();
            ProtoServices.Memories = memories;

            if (router == null) router = gameObject.GetComponent<SceneRouterClient>();
            if (router == null) router = gameObject.AddComponent<SceneRouterClient>();
            ProtoServices.Router = router;

            if (interaction != null && mainCamera != null) interaction.pickingCamera = mainCamera;
            if (cameraRig != null && player != null) cameraRig.target = player.transform;

            if (state != null) state.Init(database);
            if (events != null) events.Evaluate();

            if (ai != null && !string.IsNullOrEmpty(defaultProviderMode))
            {
                ai.SetProviderMode(defaultProviderMode);
            }
        }

        private void Start()
        {
            if (!showIntroOnStart) return;
            ui?.ShowToast("进入房间：按 Tab 查看调查笔记", 3.5f);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // F8: dump the structured investigation state (also written next to the player log).
            if (kb.f8Key.wasPressedThisFrame)
            {
                string json = state != null ? state.ExportJson() : "{}";
                Debug.Log("[Prototype][Export] investigation state:\n" + json);
                try
                {
                    string path = Path.Combine(Application.persistentDataPath, "wuthering_prototype_state.json");
                    File.WriteAllText(path, json);
                    Debug.Log("[Prototype][Export] written to " + path);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[Prototype][Export] failed: " + e.Message);
                }
            }

            // F7: cycle AI provider mock -> eileen -> dify -> http for manual testing.
            if (kb.f7Key.wasPressedThisFrame && ai != null)
            {
                string mode = (ai.providerMode ?? "mock").ToLowerInvariant();
                string next;
                switch (mode)
                {
                    case "mock": next = "eileen"; break;
                    case "eileen": next = "dify"; break;
                    case "dify": next = "http"; break;
                    default: next = "mock"; break;
                }
                ai.SetProviderMode(next);
                ui?.ShowToast("AI 模式：" + ai.ProviderName);
            }
        }
    }
}
