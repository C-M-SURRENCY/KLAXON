using UnityEngine;

namespace Klaxon.Settings
{
    /// <summary>
    /// Warm, bright, cozy "safe hangout" depot override for StagingLobby.unity ONLY.
    /// Applies non-destructively to BunkerAtmosphereController &amp; StylizedLookController so
    /// deploying into Phase1_GreyboxTest hits players with maximum dark bunker tonal whiplash!
    /// </summary>
    public sealed class StagingLobbyAtmosphereOverride : MonoBehaviour
    {
        [Header("Warm Industrial Depot Atmosphere (Zero Fog Haze!)")]
        [SerializeField] private Color warmAmbientColor = new Color(0.30f, 0.29f, 0.26f, 1f);
        [SerializeField] private float ambientIntensity = 1.05f;
        [SerializeField] private float reflectionIntensity = 0.55f;
        [SerializeField] private bool disableFog = true;
        [SerializeField] private Color fogColor = new Color(0.169f, 0.176f, 0.180f, 1f);
        [SerializeField] private float fogDensity = 0.0f;

        [Header("Softened Cel-Dither & Bloom (crisp zero-haze fits!)")]
        [SerializeField] private float lobbyDarkAnchorStrength = 0.14f;
        [SerializeField] private float lobbyPosterizeStrength = 0.42f;
        [SerializeField] private Color lobbyShadowColor = new Color(0.11f, 0.105f, 0.10f, 1f);
        [SerializeField] private float lobbyBloomThreshold = 0.96f;
        [SerializeField] private float lobbyBloomIntensity = 0.54f;

        private StylizedLookController _look;

        private void Awake()
        {
            if (disableFog)
            {
                RenderSettings.fog = false;
                RenderSettings.fogDensity = 0f;
            }
        }

        private void OnEnable()
        {
            ApplyLobbyClearAtmosphere();
        }

        private void Start()
        {
            ApplyLobbyClearAtmosphere();
        }

        private void ApplyLobbyClearAtmosphere()
        {
            if (disableFog)
            {
                RenderSettings.fog = false;
                RenderSettings.fogDensity = 0f;
            }

            BunkerAtmosphereController atmos = FindAnyObjectByType<BunkerAtmosphereController>();
            if (atmos != null)
            {
                atmos.ApplyLobbyWarmPreset(
                    warmAmbientColor, ambientIntensity, reflectionIntensity,
                    fogColor, fogDensity,
                    lobbyBloomThreshold, lobbyBloomIntensity,
                    disableFog);
            }

            _look = FindAnyObjectByType<StylizedLookController>();
            if (_look != null)
            {
                _look.SetSceneOverride(lobbyDarkAnchorStrength, lobbyPosterizeStrength, lobbyShadowColor);
            }
        }

        private void OnDisable()
        {
            _look?.ClearSceneOverride();
        }
    }
}
