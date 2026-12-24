using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Intel-Mac &amp; URP-safe simulated reflection camera for the StagingLobby crew mirror.
    /// - Renders LocalPlayerBody (Layer 9) + Default/environment + remote players.
    /// - Excludes PlayerFirstPersonArms (Layer 10) so floating viewmodel arms never double-render!
    /// - Disables MirrorCamera completely when player is farther than maxRenderDistanceM (5.5m)
    ///   AND customization UI is closed, or when mirror quad is off-screen (zero wasted frame cost!).
    /// </summary>
    public sealed class MirrorCameraController : MonoBehaviour
    {
        [SerializeField] private Camera mirrorCamera;
        [SerializeField] private Renderer mirrorSurfaceRenderer;
        [SerializeField] private RenderTexture mirrorTexture;
        [SerializeField] private Transform trackedPlayer;
        [SerializeField] private float maxRenderDistanceM = 5.5f;

        private bool _forceActiveByUi;
        private bool _isRendering;

        public Camera MirrorCamera => mirrorCamera;
        public bool IsRenderingActive => _isRendering;
        public float MaxRenderDistanceM => maxRenderDistanceM;

        public void Configure(Camera cam, Renderer surface, RenderTexture rt, Transform player = null, float maxDistM = 5.5f)
        {
            mirrorCamera = cam;
            mirrorSurfaceRenderer = surface;
            mirrorTexture = rt;
            trackedPlayer = player;
            maxRenderDistanceM = maxDistM;
            ApplyCameraConfiguration();
        }

        public void SetForceActive(bool forceActive)
        {
            _forceActiveByUi = forceActive;
            EvaluateGating();
        }

        private void Awake()
        {
            ApplyCameraConfiguration();
        }

        private void Start()
        {
            if (trackedPlayer == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) trackedPlayer = p.transform;
            }

            EvaluateGating();
        }

        private void LateUpdate()
        {
            EvaluateGating();
        }

        private void EvaluateGating()
        {
            if (mirrorCamera == null) return;
            if (trackedPlayer == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) trackedPlayer = p.transform;
            }

            float dist = trackedPlayer != null
                ? Vector3.Distance(trackedPlayer.position, transform.position)
                : 999f;

            bool withinDist = dist <= maxRenderDistanceM;
            bool visible = mirrorSurfaceRenderer == null || mirrorSurfaceRenderer.isVisible;
            bool shouldRender = _forceActiveByUi || (withinDist && visible);

            _isRendering = shouldRender;
            if (mirrorCamera.enabled != shouldRender)
            {
                mirrorCamera.enabled = shouldRender;
            }
        }

        private void ApplyCameraConfiguration()
        {
            if (mirrorCamera == null) return;
            if (mirrorTexture != null) mirrorCamera.targetTexture = mirrorTexture;
            mirrorCamera.nearClipPlane = 0.12f;
            mirrorCamera.farClipPlane = 18.0f; // spans full 14m staging garage so opposite concrete wall reflects cleanly!
            mirrorCamera.fieldOfView = 52f; // cleanly frames full stubby EOD-7 helmet-to-boots + Kalinka squat-kick!
            mirrorCamera.allowHDR = true;
            // Include LocalPlayerBody (Layer 9) + Default; EXCLUDE PlayerFirstPersonArms (Layer 10) & UI!
            int mask = ~(1 << KlaxonLayers.PlayerFirstPersonArms);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) mask &= ~(1 << uiLayer);
            mask |= (1 << KlaxonLayers.LocalPlayerBody);
            mirrorCamera.cullingMask = mask;
        }
    }
}
