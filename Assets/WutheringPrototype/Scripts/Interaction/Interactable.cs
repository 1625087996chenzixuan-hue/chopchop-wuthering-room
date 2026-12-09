using System.Collections.Generic;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Generic investigation target. One component type for every furniture piece;
    /// all text/clue/item data is looked up by <see cref="entryId"/> in the room database,
    /// so replacing the visual prefab never requires touching interaction code.
    /// </summary>
    [DisallowMultipleComponent]
    public class Interactable : MonoBehaviour
    {
        [Header("Data")]
        public string entryId = "desk_main";
        public InteractionKind kind = InteractionKind.Inspect;

        [Header("Interaction")]
        public Transform focusPoint;
        public float inspectDistance = 3.6f;

        [Header("Highlight")]
        public Renderer[] highlightRenderers;
        public Color highlightColor = new Color(1f, 0.82f, 0.35f, 1f);

        [Header("Pickup")]
        public bool hideWhenConsumed = false;
        public GameObject visualRoot;

        private readonly List<Renderer> cachedRenderers = new List<Renderer>();
        private readonly List<Color> baseColors = new List<Color>();
        private MaterialPropertyBlock block;
        private bool highlighted;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public InteractionEntryData Data
        {
            get
            {
                if (ProtoServices.Database == null) return null;
                return ProtoServices.Database.FindEntry(entryId);
            }
        }

        public string DisplayName => Data != null ? Data.displayName : entryId;
        public Vector3 FocusPosition => focusPoint != null ? focusPoint.position : transform.position;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Renderer[] source = (highlightRenderers != null && highlightRenderers.Length > 0)
                ? highlightRenderers
                : GetComponentsInChildren<Renderer>(true);

            for (int i = 0; i < source.Length; i++)
            {
                Renderer r = source[i];
                if (r == null) continue;
                Material mat = r.sharedMaterial;
                if (mat == null) continue;
                Color c = mat.HasProperty(BaseColorId) ? mat.GetColor(BaseColorId) : mat.color;
                cachedRenderers.Add(r);
                baseColors.Add(c);
            }
        }

        private void Update()
        {
            if (!hideWhenConsumed || Data == null || ProtoServices.State == null) return;

            bool consumed = !string.IsNullOrEmpty(Data.grantedItemId) && ProtoServices.State.HasItem(Data.grantedItemId);
            if (consumed)
            {
                if (visualRoot != null && visualRoot.activeSelf) visualRoot.SetActive(false);
                Collider col = GetComponent<Collider>();
                if (col != null && col.enabled) col.enabled = false;
            }
        }

        public void SetHighlight(bool on)
        {
            if (highlighted == on) return;
            highlighted = on;
            for (int i = 0; i < cachedRenderers.Count; i++)
            {
                Renderer r = cachedRenderers[i];
                if (r == null) continue;
                Color c = on ? Color.Lerp(baseColors[i], highlightColor, 0.55f) : baseColors[i];
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                block.SetColor(ColorId, c);
                block.SetColor(EmissionId, on ? highlightColor * 0.10f : Color.black);
                r.SetPropertyBlock(block);
            }
        }

        public float DistanceToPlayer()
        {
            if (ProtoServices.Player == null) return float.MaxValue;
            Vector3 a = ProtoServices.Player.transform.position;
            Vector3 b = FocusPosition;
            return Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(FocusPosition, 0.15f);
        }
    }
}
