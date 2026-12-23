using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Unevenly flickering cold green-white caged fluorescent bulkhead fixture for claustrophobic tunnel lighting.
    /// Zero allocation MaterialPropertyBlock updates so fixtures flicker cleanly with deep pools of darkness between them.
    /// </summary>
    public sealed class FlickeringFixture : MonoBehaviour
    {
        [SerializeField] private Light fixtureLight;
        [SerializeField] private Renderer tubeRenderer;
        [SerializeField] private float baseIntensity = 2.6f;
        [SerializeField] private float flickerStrength = 0.0f; // 0 = steady hum, 0.5–1.0 = failing ballast
        [SerializeField] private int seed = 101;
        [SerializeField] private Color tubeColor = new Color(0.70f, 0.90f, 0.80f, 1f);

        private float _timer;
        private float _currentMult = 1f;
        private System.Random _rng;
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _rng = new System.Random(seed);
            _mpb = new MaterialPropertyBlock();
            if (fixtureLight == null) fixtureLight = GetComponentInChildren<Light>();
        }

        public void Configure(Light l, Renderer tube, float intensity, float flicker, int rngSeed, Color color)
        {
            fixtureLight = l;
            tubeRenderer = tube;
            baseIntensity = intensity;
            flickerStrength = Mathf.Clamp01(flicker);
            seed = rngSeed;
            tubeColor = color;
            _rng = new System.Random(seed);
            Apply(1f);
        }

        private void Update()
        {
            if (flickerStrength <= 0.01f)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                if (_rng == null) _rng = new System.Random(seed);
                double r = _rng.NextDouble();
                if (r < flickerStrength * 0.22)
                {
                    // Brief ballast dropout into darkness.
                    _currentMult = 0.04f;
                    _timer = 0.06f + (float)_rng.NextDouble() * 0.14f;
                }
                else if (r < flickerStrength * 0.50)
                {
                    _currentMult = 0.35f + (float)_rng.NextDouble() * 0.35f;
                    _timer = 0.04f + (float)_rng.NextDouble() * 0.09f;
                }
                else
                {
                    _currentMult = 0.92f + (float)_rng.NextDouble() * 0.12f;
                    _timer = 0.22f + (float)_rng.NextDouble() * 1.15f;
                }

                Apply(_currentMult);
            }
        }

        private void Apply(float mult)
        {
            if (fixtureLight != null)
            {
                fixtureLight.intensity = baseIntensity * mult;
                fixtureLight.color = tubeColor;
            }

            if (tubeRenderer != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                tubeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, tubeColor * Mathf.Lerp(0.18f, 1f, mult));
                _mpb.SetColor(EmissionColorId, tubeColor * (2.4f * mult));
                tubeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
