using UnityEngine;
using UnityEngine.InputSystem;

namespace WutheringPrototype
{
    /// <summary>
    /// Minimal camera-relative third-person mover for the whitebox prototype.
    /// Uses the new Input System package (project is set to Input System only).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class ExplorationPlayer : MonoBehaviour
    {
        public float walkSpeed = 3.2f;
        public float turnSpeed = 14f;
        public float gravity = -22f;
        public Transform visualRoot;
        public float bobAmplitude = 0.035f;
        public float bobSpeed = 9f;

        [Header("Probe hooks (used by automated play-mode test)")]
        public bool useProbeInput;
        public Vector2 probeMove;

        private CharacterController controller;
        private float verticalVelocity;
        private float bobPhase;
        private Vector3 visualBasePosition;

        public bool IsMoving { get; private set; }
        public Vector3 LastMoveDirection { get; private set; } = Vector3.forward;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (visualRoot != null) visualBasePosition = visualRoot.localPosition;
        }

        private void Update()
        {
            Vector2 input = ReadMoveInput();
            IsMoving = input.sqrMagnitude > 0.01f;

            Vector3 wish = Vector3.zero;
            if (IsMoving)
            {
                Transform cam = ProtoServices.CameraRig != null ? ProtoServices.CameraRig.transform : null;
                Vector3 forward = cam != null ? cam.forward : Vector3.forward;
                Vector3 right = cam != null ? cam.right : Vector3.right;
                forward.y = 0f;
                right.y = 0f;
                forward.Normalize();
                right.Normalize();
                wish = (forward * input.y + right * input.x).normalized;
                LastMoveDirection = wish;

                if (visualRoot != null)
                {
                    Quaternion look = Quaternion.LookRotation(wish, Vector3.up);
                    visualRoot.rotation = Quaternion.Slerp(visualRoot.rotation, look, turnSpeed * Time.deltaTime);
                }
            }

            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += gravity * Time.deltaTime;

            controller.Move((wish * walkSpeed + Vector3.up * verticalVelocity) * Time.deltaTime);

            ApplyWalkBob();
        }

        private void ApplyWalkBob()
        {
            if (visualRoot == null) return;
            Vector3 pos = visualBasePosition;
            if (IsMoving && controller.isGrounded)
            {
                bobPhase += Time.deltaTime * bobSpeed;
                pos.y += Mathf.Abs(Mathf.Sin(bobPhase)) * bobAmplitude;
                pos.x += Mathf.Sin(bobPhase * 0.5f) * bobAmplitude * 0.4f;
            }
            else
            {
                bobPhase = 0f;
            }
            visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, pos, 14f * Time.deltaTime);
        }

        private Vector2 ReadMoveInput()
        {
            if (useProbeInput) return probeMove;
            if (ProtoServices.PlayerMoveLocked) return Vector2.zero;

            Keyboard kb = Keyboard.current;
            if (kb == null) return Vector2.zero;

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
        }

        /// <summary>Teleport helper used by the scene builder / probe.</summary>
        public void PlaceAt(Vector3 position)
        {
            if (controller != null) controller.enabled = false;
            transform.position = position;
            if (controller != null) controller.enabled = true;
            verticalVelocity = 0f;
        }
    }
}
