using System;
using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// The only place where an AI suggestion becomes a game action.
    /// Validates action type, target id and live game state; rejects everything else with a reason.
    /// </summary>
    public class AIActionDispatcher : MonoBehaviour
    {
        /// <summary>Objects the AI is allowed to point at (first version).</summary>
        public static readonly string[] AllowedObjectIds =
        {
            "desk_main",
            "desk_note",
            "wardrobe_main"
        };

        public float focusHoldSeconds = 1.8f;
        public float focusDistance = 2.8f;

        private readonly List<AIActionExecution> lastExecutions = new List<AIActionExecution>();

        public IReadOnlyList<AIActionExecution> LastExecutions => lastExecutions;
        public string LastSource { get; private set; } = "";
        public int AcceptedCount { get; private set; }
        public int RejectedCount { get; private set; }

        public event Action Changed;

        public List<AIActionExecution> Dispatch(List<AIAction> actions, string source)
        {
            LastSource = source ?? "";
            lastExecutions.Clear();
            AcceptedCount = 0;
            RejectedCount = 0;

            if (actions != null)
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    AIActionExecution exec = Execute(actions[i]);
                    lastExecutions.Add(exec);
                    if (exec.accepted) AcceptedCount++;
                    else RejectedCount++;
                }
            }

            if (lastExecutions.Count == 0)
            {
                lastExecutions.Add(new AIActionExecution
                {
                    type = "none",
                    accepted = true,
                    result = "AI 未建议任何场景动作"
                });
            }

            Changed?.Invoke();
            return new List<AIActionExecution>(lastExecutions);
        }

        /// <summary>Convenience for tests / debug tools.</summary>
        public AIActionExecution DispatchSingle(string type, string targetId, string source = "manual")
        {
            var list = new List<AIAction> { new AIAction { type = type, target_id = targetId } };
            List<AIActionExecution> result = Dispatch(list, source);
            return result[0];
        }

        private AIActionExecution Execute(AIAction action)
        {
            var exec = new AIActionExecution
            {
                type = action != null ? action.type : "none",
                targetId = action != null ? action.target_id : "",
                accepted = false
            };

            if (action == null)
            {
                exec.reason = "动作数据为空";
                return exec;
            }

            switch (action.ParsedType)
            {
                case AIActionType.None:
                    exec.accepted = true;
                    exec.result = "AI 保持普通对话，不改变场景";
                    return exec;

                case AIActionType.FocusObject:
                    return ExecuteFocus(action, exec);

                case AIActionType.OfferMemory:
                    return ExecuteOfferMemory(action, exec);

                default:
                    exec.reason = "未知动作类型，已拒绝";
                    return exec;
            }
        }

        private AIActionExecution ExecuteFocus(AIAction action, AIActionExecution exec)
        {
            string id = action.target_id ?? "";
            if (!IsAllowedObject(id))
            {
                exec.reason = $"目标 {id} 不在物件白名单内";
                return exec;
            }

            PrototypeRoomDatabase db = ProtoServices.Database;
            InteractionEntryData entry = db != null ? db.FindEntry(id) : null;
            if (entry == null)
            {
                exec.reason = $"数据库中不存在物件 {id}";
                return exec;
            }

            if (ProtoServices.Inspect != null && ProtoServices.Inspect.IsActive)
            {
                exec.reason = "玩家正在观察模式中，镜头动作已取消";
                return exec;
            }

            Interactable target = FindInteractable(id);
            if (target == null)
            {
                exec.reason = $"场景中找不到物件 {id}";
                return exec;
            }

            // 不强行打断对话：只登记一个“查看相关物件”入口，由玩家点击后再动镜头
            PendingFocusId = id;
            PendingFocusLabel = entry.displayName;
            ProtoServices.UI?.ShowFocusOffer(entry.displayName, id);
            ProtoServices.State?.SetLastAction("ai_focus_offer:" + id);

            exec.accepted = true;
            exec.result = $"已提供查看入口：{entry.displayName}（等待玩家点击，未自动移动镜头）";
            return exec;
        }

        public string PendingFocusId { get; private set; } = "";
        public string PendingFocusLabel { get; private set; } = "";

        public void ClearPendingFocus()
        {
            PendingFocusId = "";
            PendingFocusLabel = "";
            ProtoServices.UI?.HideFocusOffer();
        }

        /// <summary>Called by the UI button the player presses.</summary>
        public bool ExecuteFocusNow(string entryId)
        {
            if (!IsAllowedObject(entryId)) return false;

            InteractionEntryData entry = ProtoServices.Database != null ? ProtoServices.Database.FindEntry(entryId) : null;
            if (entry == null) return false;

            if (ProtoServices.Inspect != null && ProtoServices.Inspect.IsActive) return false;

            Interactable target = FindInteractable(entryId);
            if (target == null) return false;

            ProtoServices.CameraRig?.FocusBriefly(target.FocusPosition, focusDistance, focusHoldSeconds);
            ProtoServices.UI?.FlashObjectById(entryId);
            ProtoServices.UI?.ShowToast("正在查看：" + entry.displayName, 2f);
            ProtoServices.State?.SetLastAction("player_focus:" + entryId);
            ClearPendingFocus();
            return true;
        }

        private AIActionExecution ExecuteOfferMemory(AIAction action, AIActionExecution exec)
        {
            string id = action.target_id ?? "";

            if (ProtoServices.Memories == null)
            {
                exec.reason = "记忆资源注册表未初始化";
                return exec;
            }

            MemoryResourceData memory = ProtoServices.Memories.Find(id);
            if (memory == null)
            {
                exec.reason = $"记忆资源 {id} 不在白名单内";
                return exec;
            }

            string missing = ProtoServices.Memories.MissingReason(id);
            if (!string.IsNullOrEmpty(missing))
            {
                exec.reason = "前置条件未满足：" + missing;
                return exec;
            }

            ProtoServices.UI?.ShowToast("已发现新的记忆关联：" + memory.displayName, 3.2f);
            ProtoServices.UI?.SetFocusHint("可再次调查：" + memory.anchorEntryId);
            ProtoServices.State?.SetLastAction("ai_offer_memory:" + id);

            exec.accepted = true;
            exec.result = $"记忆入口已开放：{memory.displayName}（需玩家回到 {memory.anchorEntryId} 主动调查）";
            return exec;
        }

        public static bool IsAllowedObject(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < AllowedObjectIds.Length; i++)
            {
                if (AllowedObjectIds[i] == id) return true;
            }
            return false;
        }

        private static Interactable FindInteractable(string entryId)
        {
            Interactable[] all = UnityEngine.Object.FindObjectsOfType<Interactable>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].entryId == entryId) return all[i];
            }
            return null;
        }
    }
}
