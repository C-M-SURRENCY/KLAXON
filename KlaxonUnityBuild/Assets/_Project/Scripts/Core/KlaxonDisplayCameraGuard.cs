using UnityEngine;
using UnityEngine.SceneManagement;

namespace Klaxon.Core
{
    /// <summary>
    /// Zero-cost persistent guard preventing "Display 1 No cameras rendering" across
    /// FishNet LoadGlobalScenes(ReplaceOption.All) async swaps, Editor reloads, or brief
    /// camera-handoff frames. Uses a pre-allocated Camera[] buffer (zero per-frame GC).
    /// </summary>
    [DefaultExecutionOrder(900)]
    public sealed class KlaxonDisplayCameraGuard : MonoBehaviour
    {
        private static KlaxonDisplayCameraGuard _instance;
        private static readonly Camera[] CameraBuffer = new Camera[16];

        private Camera _fallbackCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureCreated()
        {
            if (_instance != null) return;
            GameObject go = new GameObject("KlaxonDisplayCameraGuard");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<KlaxonDisplayCameraGuard>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            GameObject camGo = new GameObject("FallbackBlackCamera_Display0");
            camGo.transform.SetParent(transform, false);
            camGo.tag = "Untagged";

            _fallbackCamera = camGo.AddComponent<Camera>();
            _fallbackCamera.clearFlags = CameraClearFlags.SolidColor;
            _fallbackCamera.backgroundColor = new Color(0.035f, 0.040f, 0.038f, 1f);
            _fallbackCamera.cullingMask = 0;
            _fallbackCamera.depth = -100f;
            _fallbackCamera.targetDisplay = 0;
            _fallbackCamera.allowHDR = false;
            _fallbackCamera.allowMSAA = false;
            _fallbackCamera.useOcclusionCulling = false;
            _fallbackCamera.enabled = false;

            SceneManager.activeSceneChanged += OnSceneTransition;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            Evaluate();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SceneManager.activeSceneChanged -= OnSceneTransition;
                SceneManager.sceneUnloaded -= OnSceneUnloaded;
                _instance = null;
            }
        }

        private void OnSceneTransition(Scene prev, Scene next) => Evaluate();
        private void OnSceneUnloaded(Scene unloaded) => Evaluate();

        private void LateUpdate()
        {
            Evaluate();
        }

        private void Evaluate()
        {
            if (_fallbackCamera == null) return;

            int count = Camera.GetAllCameras(CameraBuffer);
            bool hasDisplay0Camera = false;
            int limit = Mathf.Min(count, CameraBuffer.Length);
            for (int i = 0; i < limit; i++)
            {
                Camera c = CameraBuffer[i];
                if (c != null && c != _fallbackCamera && c.isActiveAndEnabled && c.targetTexture == null && c.targetDisplay == 0)
                {
                    hasDisplay0Camera = true;
                    break;
                }
            }

            bool needFallback = !hasDisplay0Camera;
            if (_fallbackCamera.enabled != needFallback)
            {
                _fallbackCamera.enabled = needFallback;
            }
        }
    }
}
