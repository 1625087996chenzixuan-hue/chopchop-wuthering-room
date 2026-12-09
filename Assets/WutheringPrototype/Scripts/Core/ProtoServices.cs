using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Tiny static locator so the prototype parts do not need serialized cross-references.
    /// Bootstrap assigns these at scene start.
    /// </summary>
    public static class ProtoServices
    {
        public static PrototypeGameState State;
        public static PrototypeRoomDatabase Database;
        public static PrototypeUI UI;
        public static InteractionService Interaction;
        public static InspectModeController Inspect;
        public static OrbitCameraRig CameraRig;
        public static AIDialogueService AI;
        public static InvestigationEventService Events;
        public static InventoryService Inventory;
        public static ExplorationPlayer Player;
        public static AIActionDispatcher Dispatcher;
        public static MemoryResourceRegistry Memories;
        public static SceneRouterClient Router;

        public static bool CameraOrbitLocked =>
            (UI != null && UI.BlocksCameraInput) || (Inspect != null && Inspect.IsActive);

        public static bool PlayerMoveLocked =>
            (UI != null && UI.IsModalOpen) || (Inspect != null && Inspect.IsActive);

        public static bool ClickOnWorldBlocked =>
            (UI != null && UI.IsModalOpen) || (Inspect != null && Inspect.IsActive);

        public static void Reset()
        {
            State = null;
            Database = null;
            UI = null;
            Interaction = null;
            Inspect = null;
            CameraRig = null;
            AI = null;
            Events = null;
            Inventory = null;
            Player = null;
            Dispatcher = null;
            Memories = null;
            Router = null;
        }
    }
}
