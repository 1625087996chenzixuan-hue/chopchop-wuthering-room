using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Attached to a wall section. Fades the wall out when it sits between the camera
    /// and the player so the cutaway room stays readable.
    /// </summary>
    public class WallFader : MonoBehaviour
    {
        public float visibleAlpha = 1f;
        public float hiddenAlpha = 0.08f;
        public float fadeSpeed = 6f;

        private Renderer[] renderers;
        private Color[] baseColors;
        private MaterialPropertyBlock block;
        private float currentAlpha = 1f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            baseColors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                Material mat = renderers[i] != null ? renderers[i].sharedMaterial : null;
                baseColors[i] = mat != null && mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : Color.white;
            }
            currentAlpha = visibleAlpha;
            ApplyAlpha(visibleAlpha);
        }

        private void LateUpdate()
        {
            if (ProtoServices.CameraRig == null || ProtoServices.Player == null) return;

            Transform cam = ProtoServices.CameraRig.transform;
            Transform player = ProtoServices.Player.transform;

            bool blocking = false;
            Vector3 from = cam.position;
            Vector3 to = player.position + Vector3.up * 1f;
            Vector3 dir = to - from;
            float dist = dir.magnitude;

            if (dist > 0.01f)
            {
                RaycastHit hit;
                if (Physics.Raycast(from, dir.normalized, out hit, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    blocking = hit.collider != null && hit.collider.transform.IsChildOf(transform);
                }
            }

            float goal = blocking ? hiddenAlpha : visibleAlpha;
            currentAlpha = Mathf.Lerp(currentAlpha, goal, fadeSpeed * Time.deltaTime);
            ApplyAlpha(currentAlpha);
        }

        private void ApplyAlpha(float alpha)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                Color c = baseColors != null && i < baseColors.Length ? baseColors[i] : Color.white;
                c.a = alpha;
                block.SetColor(BaseColorId, c);
                block.SetColor(ColorId, c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
