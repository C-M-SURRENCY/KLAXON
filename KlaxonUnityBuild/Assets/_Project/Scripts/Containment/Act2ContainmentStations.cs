using System;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    public enum ContainmentStationType
    {
        CoolantBreaker,
        StabilizerRod,
        AirlockSealLever
    }

    /// <summary>
    /// Tactile Hold-E station for Act 2 (CoolantBreaker x2: 1.2s, StabilizerRod x3: 2.0s)
    /// and Act 3 (AirlockSealLever: 2.0s).
    /// </summary>
    public sealed class ContainmentStationInteractable : MonoBehaviour, IProgressInteractable
    {
        [SerializeField] private ContainmentStationType stationType = ContainmentStationType.CoolantBreaker;
        [SerializeField] private string stationLabel = "COOLANT BREAKER";
        [SerializeField] private Renderer indicatorRenderer;
        [SerializeField] private Transform animatedLever;

        private bool _completed;
        private bool _armed;
        private float _progressSec;
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public event Action<ContainmentStationInteractable> OnStationCompleted;

        public ContainmentStationType StationType => stationType;
        public bool IsCompleted => _completed;
        public bool IsArmed => _armed;
        public float HoldDurationSec => stationType == ContainmentStationType.CoolantBreaker
            ? GameConstants.BREAKER_FLIP_HOLD_SEC
            : GameConstants.STABILIZER_ROD_HOLD_SEC;
        public float HoldProgressNormalized => HoldDurationSec > 0.01f ? Mathf.Clamp01(_progressSec / HoldDurationSec) : 0f;

        public string PromptKey
        {
            get
            {
                if (_completed) return $"{stationLabel} — ENGAGED";
                if (!_armed) return $"{stationLabel} — LOCK BOMB IN CRADLE";
                string verb = stationType == ContainmentStationType.CoolantBreaker
                    ? "Pull Breaker"
                    : stationType == ContainmentStationType.StabilizerRod
                        ? "Lock Rod"
                        : "Pull Airlock Seal";
                return _progressSec > 0.01f
                    ? $"[Hold E] {verb} ({HoldProgressNormalized * 100f:0}%)"
                    : $"[Hold E] {verb}";
            }
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            RefreshVisual();
        }

        public void Configure(ContainmentStationType type, string label, Renderer indicator, Transform lever = null)
        {
            stationType = type;
            stationLabel = label;
            indicatorRenderer = indicator;
            animatedLever = lever;
            RefreshVisual();
        }

        public void SetArmed(bool armed)
        {
            _armed = armed;
            RefreshVisual();
        }

        public bool CanInteract(PlayerContext ctx) => _armed && !_completed;

        public void OnInteractStart(PlayerContext ctx) => _progressSec = 0f;

        public void OnInteractTick(PlayerContext ctx, float dt)
        {
            if (_completed) return;
            _progressSec += dt;
            if (_progressSec >= HoldDurationSec)
            {
                OnInteractComplete(ctx);
            }
        }

        public void OnInteractComplete(PlayerContext ctx)
        {
            if (_completed) return;
            _completed = true;
            _progressSec = 0f;
            if (animatedLever != null)
            {
                animatedLever.localRotation *= Quaternion.Euler(45f, 0f, 0f);
            }

            RefreshVisual();
            OnStationCompleted?.Invoke(this);
        }

        public void OnInteractCancel(PlayerContext ctx) => _progressSec = 0f;

        public void ResetStation()
        {
            _completed = false;
            _armed = false;
            _progressSec = 0f;
            RefreshVisual();
        }

        public void ApplyNetworkState(bool armed, bool completed)
        {
            bool newlyCompleted = completed && !_completed;
            _armed = armed;
            _completed = completed;
            if (newlyCompleted && animatedLever != null)
            {
                animatedLever.localRotation *= Quaternion.Euler(45f, 0f, 0f);
            }

            RefreshVisual();
        }

        private void RefreshVisual()
        {
            if (indicatorRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            Color c;
            float intensity;
            if (_completed)
            {
                c = new Color(0.22f, 0.88f, 0.36f, 1f);
                intensity = 1.6f;
            }
            else if (_armed)
            {
                c = new Color(1.0f, 0.62f, 0.12f, 1f);
                intensity = 2.6f;
            }
            else
            {
                c = new Color(0.22f, 0.24f, 0.23f, 1f);
                intensity = 0.05f;
            }

            indicatorRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(EmissionColorId, c * intensity);
            indicatorRenderer.SetPropertyBlock(_mpb);
        }
    }
}
