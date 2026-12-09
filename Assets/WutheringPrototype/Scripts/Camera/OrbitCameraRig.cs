using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WutheringPrototype
{
    /// <summary>
    /// Isometric-ish orbit camera. RMB drag = orbit, wheel = smooth zoom, F = reset.
    /// Supports a "focus" mode used by the inspect panel and a soft room-bounds clamp.
    /// </summary>
    public class OrbitCameraRig : MonoBehaviour
    {
        [Header("Target")]
        public Transform target;
        public Vector3 pivotOffset = new Vector3(0f, 1.15f, 0f);

        [Header("Angles")]
        public float yaw = 38f;
        public float pitch = 36f;
        public float distance = 9f;
        public float minPitch = 12f;
        public float maxPitch = 78f;
        public float minDistance = 3.5f;
        public float maxDistance = 15f;

        [Header("Feel")]
        public float rotationSensitivity = 0.22f;
        public float zoomSpeed = 1.8f;
        public float smoothTime = 0.08f;
        public float resetSmoothTime = 0.35f;

        [Header("Room clamp")]
        public bool clampInsideRoom = true;
        public Vector3 roomCenter = Vector3.zero;
        public Vector3 roomSize = new Vector3(9f, 4f, 7f);

        private float targetYaw;
        private float targetPitch;
        private float targetDistance;
        private float currentYaw;
        private float currentPitch;
        private float currentDistance;
        private float yawVelocity;
        private float pitchVelocity;
        private float distanceVelocity;

        private Vector3 savedYawPitchDistance;
        private bool initialized;

        public bool FocusMode { get; private set; }
        public Vector3 FocusPoint { get; private set; }
        public float FocusDistance { get; private set; } = 2.6f;
        public float DefaultYaw { get; private set; }
        public float DefaultPitch { get; private set; }
        public float DefaultDistance { get; private set; }

        public float CurrentYaw => currentYaw;
        public float CurrentPitch => currentPitch;
        public float CurrentDistance => currentDistance;

        private void Start()
        {
            DefaultYaw = yaw;
            DefaultPitch = pitch;
            DefaultDistance = distance;
            targetYaw = currentYaw = yaw;
            targetPitch = currentPitch = pitch;
            targetDistance = currentDistance = distance;
            initialized = true;
            ApplyTransform();
        }

        private void Update()
        {
            HandleInput();

            float yawT = FocusMode ? 0.06f : smoothTime;
            float pitchT = FocusMode ? 0.06f : smoothTime;
            float distT = FocusMode ? 0.08f : smoothTime;

            currentYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref yawVelocity, yawT);
            currentPitch = Mathf.SmoothDamp(currentPitch, targetPitch, ref pitchVelocity, pitchT);
            currentDistance = Mathf.SmoothDamp(currentDistance, targetDistance, ref distanceVelocity, distT);
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            ApplyTransform();
        }

        private void HandleInput()
        {
            if (ProtoServices.CameraOrbitLocked) return;

            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            bool rightHeld = mouse.rightButton.isPressed;
            if (rightHeld)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (delta.sqrMagnitude > 0f) RotateBy(delta);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) ZoomBy(scroll / 120f);

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) ResetView();
        }

        public void RotateBy(Vector2 screenDelta)
        {
            targetYaw += screenDelta.x * rotationSensitivity;
            targetPitch -= screenDelta.y * rotationSensitivity;
            targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
        }

        public void ZoomBy(float normalizedAmount)
        {
            float baseDistance = FocusMode ? FocusDistance : targetDistance;
            float next = baseDistance - normalizedAmount * zoomSpeed;
            next = Mathf.Clamp(next, FocusMode ? 1.1f : minDistance, FocusMode ? 4.2f : maxDistance);
            if (FocusMode) FocusDistance = next;
            else targetDistance = next;
        }

        public void ResetView()
        {
            if (FocusMode) ExitFocus();
            targetYaw = DefaultYaw;
            targetPitch = DefaultPitch;
            targetDistance = DefaultDistance;
            currentYaw = DefaultYaw;
            currentPitch = DefaultPitch;
            currentDistance = DefaultDistance;
            yawVelocity = pitchVelocity = distanceVelocity = 0f;
        }

        public void EnterFocus(Vector3 worldPoint, float focusDistance, float focusYaw, float focusPitch)
        {
            if (!FocusMode)
            {
                savedYawPitchDistance = new Vector3(targetYaw, targetPitch, targetDistance);
            }
            FocusMode = true;
            FocusPoint = worldPoint;
            FocusDistance = Mathf.Clamp(focusDistance, 1.1f, 4.5f);
            targetYaw = focusYaw;
            targetPitch = Mathf.Clamp(focusPitch, minPitch, maxPitch);
            yawVelocity = pitchVelocity = distanceVelocity = 0f;
        }

        public void ExitFocus()
        {
            if (!FocusMode) return;
            FocusMode = false;
            targetYaw = savedYawPitchDistance.x;
            targetPitch = savedYawPitchDistance.y;
            targetDistance = savedYawPitchDistance.z;
        }

        /// <summary>
        /// AI/debug helper: ease onto a point, hold for a moment, then hand control back.
        /// Ignored while the player is already in close-up inspect mode.
        /// </summary>
        public void FocusBriefly(Vector3 worldPoint, float focusDistanceMeters, float holdSeconds)
        {
            if (FocusMode) return;
            if (briefFocus != null) StopCoroutine(briefFocus);
            briefFocus = StartCoroutine(BriefFocusRoutine(worldPoint, focusDistanceMeters, holdSeconds));
        }

        private Coroutine briefFocus;

        private IEnumerator BriefFocusRoutine(Vector3 worldPoint, float focusDistanceMeters, float holdSeconds)
        {
            EnterFocus(worldPoint, focusDistanceMeters, currentYaw, 24f);
            yield return new WaitForSeconds(Mathf.Max(0.3f, holdSeconds));
            ExitFocus();
            briefFocus = null;
        }

        private void ApplyTransform()
        {
            Vector3 pivot = FocusMode
                ? FocusPoint
                : (target != null ? target.position + pivotOffset : pivotOffset);

            float d = FocusMode ? FocusDistance : currentDistance;
            Quaternion rot = Quaternion.Euler(currentPitch, currentYaw, 0f);
            Vector3 pos = pivot - rot * Vector3.forward * d;

            if (clampInsideRoom && !FocusMode)
            {
                Vector3 half = roomSize * 0.5f;
                pos.x = Mathf.Clamp(pos.x, roomCenter.x - half.x, roomCenter.x + half.x);
                pos.z = Mathf.Clamp(pos.z, roomCenter.z - half.z, roomCenter.z + half.z);
                pos.y = Mathf.Max(pos.y, roomCenter.y + 0.9f);
            }

            transform.position = pos;
            transform.rotation = rot;
        }
    }
}
