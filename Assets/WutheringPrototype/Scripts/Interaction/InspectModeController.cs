using UnityEngine;
using UnityEngine.InputSystem;

namespace WutheringPrototype
{
    /// <summary>
    /// Close-up examine mode: camera eases onto the object, RMB drags the object,
    /// Esc returns to exploration without touching the player state.
    /// The object's original rotation is cached on enter and smoothly restored on exit,
    /// so inspecting never leaves furniture permanently turned.
    /// </summary>
    public class InspectModeController : MonoBehaviour
    {
        public Interactable Current { get; private set; }
        public bool IsActive => Current != null;

        [Header("Feel")]
        public float autoRotateSpeed = 18f;
        public float dragSensitivity = 0.45f;
        public float restoreDuration = 0.18f;

        private Quaternion entryRotation;
        private Transform restoreTarget;
        private Quaternion restoreFrom;
        private Quaternion restoreTo;
        private float restoreElapsed;
        private bool restoring;

        public void Enter(Interactable target)
        {
            if (target == null) return;

            // If a previous object is still easing back, snap it home first so we cache the real pose.
            if (restoring) FinishRestore();

            Current = target;
            entryRotation = target.transform.rotation;

            ProtoServices.State?.SetFocus(target.entryId);
            target.SetHighlight(true);

            float radius = EstimateRadius(target);
            float dist = Mathf.Clamp(radius * 2.1f, 1.3f, 4.2f);
            float yaw = ProtoServices.CameraRig != null ? ProtoServices.CameraRig.CurrentYaw : 0f;

            ProtoServices.CameraRig?.EnterFocus(target.FocusPosition, dist, yaw, 22f);
            ProtoServices.UI?.OpenInspect(target);
        }

        public void Exit()
        {
            if (Current == null) return;

            Current.SetHighlight(false);
            BeginRestore(Current.transform, entryRotation);
            Current = null;

            ProtoServices.CameraRig?.ExitFocus();
            ProtoServices.UI?.CloseInspect();
            ProtoServices.State?.SetFocus("");
        }

        private void Update()
        {
            if (restoring) TickRestore();

            if (Current == null) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Exit();
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (Mathf.Abs(delta.x) > 0.01f)
                {
                    Current.transform.Rotate(Vector3.up, -delta.x * dragSensitivity, Space.World);
                }
            }
            else
            {
                Current.transform.Rotate(Vector3.up, autoRotateSpeed * Time.deltaTime * 0.35f, Space.World);
            }
        }

        private void BeginRestore(Transform target, Quaternion rotation)
        {
            if (target == null) return;
            restoreTarget = target;
            restoreFrom = target.rotation;
            restoreTo = rotation;
            restoreElapsed = 0f;
            restoring = true;
        }

        private void TickRestore()
        {
            if (restoreTarget == null)
            {
                restoring = false;
                return;
            }

            restoreElapsed += Time.deltaTime;
            float k = Mathf.Clamp01(restoreElapsed / Mathf.Max(0.01f, restoreDuration));
            float eased = k * k * (3f - 2f * k); // smoothstep
            restoreTarget.rotation = Quaternion.Slerp(restoreFrom, restoreTo, eased);

            if (k >= 1f) FinishRestore();
        }

        private void FinishRestore()
        {
            if (restoreTarget != null) restoreTarget.rotation = restoreTo;
            restoreTarget = null;
            restoring = false;
        }

        private static float EstimateRadius(Interactable target)
        {
            Renderer[] rs = target.GetComponentsInChildren<Renderer>();
            if (rs == null || rs.Length == 0) return 1f;

            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return Mathf.Max(0.35f, b.extents.magnitude);
        }
    }
}
