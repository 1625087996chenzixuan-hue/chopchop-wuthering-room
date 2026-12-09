using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace WutheringPrototype
{
    /// <summary>
    /// Screen-space picking: hover highlight, distance gate, click to investigate.
    /// </summary>
    public class InteractionService : MonoBehaviour
    {
        public Camera pickingCamera;
        public float rayLength = 80f;
        public float promptMaxDistance = 12f;

        public Interactable Hovered { get; private set; }
        public string PromptText { get; private set; } = "";

        private void Update()
        {
            if (ProtoServices.ClickOnWorldBlocked)
            {
                SetHover(null);
                PromptText = "";
                if (ProtoServices.UI != null) ProtoServices.UI.SetInteractionPrompt("");
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null || pickingCamera == null) return;

            if (PointerOverUI())
            {
                SetHover(null);
                PromptText = "";
                if (ProtoServices.UI != null) ProtoServices.UI.SetInteractionPrompt("");
                return;
            }

            Vector2 screenPos = mouse.position.ReadValue();
            Ray ray = pickingCamera.ScreenPointToRay(screenPos);
            RaycastHit hit;
            Interactable target = null;
            if (Physics.Raycast(ray, out hit, rayLength, ~0, QueryTriggerInteraction.Ignore))
            {
                target = hit.collider.GetComponentInParent<Interactable>();
            }

            SetHover(target);
            UpdatePrompt(target);

            if (mouse.leftButton.wasPressedThisFrame && target != null)
            {
                TryInteract(target);
            }
        }

        private void UpdatePrompt(Interactable target)
        {
            if (target == null)
            {
                PromptText = "";
            }
            else
            {
                float d = target.DistanceToPlayer();
                if (target.kind == InteractionKind.Npc)
                {
                    PromptText = d <= 2.6f
                        ? $"[鼠标左键] 与 {target.DisplayName} 交谈"
                        : $"{target.DisplayName}（走近后交谈）";
                }
                else if (target.kind == InteractionKind.Pickup)
                {
                    PromptText = d <= target.inspectDistance
                        ? $"[鼠标左键] 查看 {target.DisplayName}"
                        : $"{target.DisplayName} · 距离过远，请靠近后调查";
                }
                else
                {
                    PromptText = d <= target.inspectDistance
                        ? $"[鼠标左键] 调查 {target.DisplayName}"
                        : $"{target.DisplayName} · 距离过远，请靠近后调查";
                }
            }

            if (ProtoServices.UI != null) ProtoServices.UI.SetInteractionPrompt(PromptText);
        }

        public void TryInteract(Interactable target)
        {
            if (target == null) return;

            if (target.kind == InteractionKind.Npc)
            {
                float npcDist = target.DistanceToPlayer();
                if (npcDist > 6f)
                {
                    ProtoServices.UI?.ShowToast("距离过远，请靠近后交谈");
                    return;
                }
                ProtoServices.AI?.OpenDialogue(target);
                return;
            }

            if (target.DistanceToPlayer() > target.inspectDistance)
            {
                ProtoServices.UI?.ShowToast("距离过远，请靠近后调查");
                return;
            }

            ProtoServices.Inspect?.Enter(target);
        }

        private void SetHover(Interactable next)
        {
            if (Hovered == next) return;
            if (Hovered != null) Hovered.SetHighlight(false);
            Hovered = next;
            if (Hovered != null) Hovered.SetHighlight(true);
        }

        private static bool PointerOverUI()
        {
            EventSystem es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        /// <summary>Probe helper: pick at an explicit screen point.</summary>
        public Interactable PickAt(Vector2 screenPoint)
        {
            if (pickingCamera == null) return null;
            Ray ray = pickingCamera.ScreenPointToRay(screenPoint);
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, rayLength, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.collider.GetComponentInParent<Interactable>();
            }
            return null;
        }
    }
}
