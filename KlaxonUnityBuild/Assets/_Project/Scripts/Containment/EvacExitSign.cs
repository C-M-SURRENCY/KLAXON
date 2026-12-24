using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Diegetic Constructivist "EXIT &lt;-" wall sign placed along the generated bunker spine.
    /// Reads as faded stenciled paint during Acts 1-2, then snaps into a bright pulsing
    /// phosphor-mint (#4BFF9A) / crimson (#FF2418) evacuation beacon during Act 3 Evacuation!
    /// </summary>
    public sealed class EvacExitSign : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private TextMesh labelMesh;
        [SerializeField] private Renderer backingPlateRenderer;

        private MaterialPropertyBlock _mpb;

        public void Configure(TextMesh mesh, Renderer backingRend)
        {
            labelMesh = mesh;
            backingPlateRenderer = backingRend;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (labelMesh == null) labelMesh = GetComponentInChildren<TextMesh>();
        }

        private void Update()
        {
            bool evac = EmergencyKlaxonSystem.IsEmergencyActive;
            if (labelMesh != null)
            {
                if (evac)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7.5f);
                    labelMesh.color = Color.Lerp(new Color(0.29f, 1.0f, 0.60f, 1f), new Color(1.0f, 0.14f, 0.09f, 1f), pulse * 0.45f);
                }
                else
                {
                    labelMesh.color = new Color(0.46f, 0.50f, 0.46f, 0.85f);
                }
            }

            if (backingPlateRenderer != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                backingPlateRenderer.GetPropertyBlock(_mpb);
                Color col = evac ? new Color(0.29f, 1.0f, 0.60f, 1f) : new Color(0.12f, 0.14f, 0.13f, 1f);
                _mpb.SetColor(BaseColorId, col);
                _mpb.SetColor(EmissionColorId, evac ? col * (1.8f + 0.8f * Mathf.Sin(Time.time * 7.5f)) : Color.black);
                backingPlateRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
