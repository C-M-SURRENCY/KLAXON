using System;
using Klaxon.Acoustics;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Leaking pipe station for refilling an EMPTY Cooling Canteen over PIPE_REFILL_HOLD_SEC (3.0s).
    /// Supports both legacy CanteenItem and physical WorldItemPickup (Kind == Canteen).
    /// </summary>
    public sealed class LeakingPipe : MonoBehaviour, IProgressInteractable
    {
        [SerializeField] private float refillAcousticIntervalSec = 1.0f;

        private LeakingPipeState _state = LeakingPipeState.Active;
        private float _acousticTimer;
        private float _holdProgressSec;

        public event Action<LeakingPipeState> OnStateChanged;
        public event Action<float> OnRefillProgressChanged;

        public LeakingPipeState State => _state;
        public float HoldDurationSec => GameConstants.PIPE_REFILL_HOLD_SEC;
        public float HoldProgressNormalized => Mathf.Clamp01(_holdProgressSec / HoldDurationSec);

        public string PromptKey => _state == LeakingPipeState.Refilling
            ? $"[HOLD E] Refilling Canteen ({_holdProgressSec:0.0}s)"
            : "[HOLD E] Refill Canteen";

        public bool CanInteract(PlayerContext ctx)
        {
            if (ctx == null) return false;
            if (ctx.EquippedItem is CanteenItem c) return c.CanRefill();
            if (ctx.EquippedItem is WorldItemPickup p) return p.Kind == WorldItemKind.Canteen && p.Charges == 0;
            return false;
        }

        public void OnInteractStart(PlayerContext ctx)
        {
            if (!CanInteract(ctx)) return;

            _holdProgressSec = 0f;
            _acousticTimer = 0f;
            if (ctx.EquippedItem is CanteenItem c) c.BeginRefill();
            SetState(LeakingPipeState.Refilling);
            AcousticBus.Emit(AcousticEventId.ACT_PIPE_DRIP, transform.position, 14.0f, 0, 0);
        }

        public void OnInteractTick(PlayerContext ctx, float dt)
        {
            if (_state != LeakingPipeState.Refilling) return;
            if (!CanInteract(ctx))
            {
                OnInteractCancel(ctx);
                return;
            }

            _holdProgressSec += dt;
            _acousticTimer += dt;
            if (_acousticTimer >= refillAcousticIntervalSec)
            {
                _acousticTimer = 0f;
                AcousticBus.Emit(AcousticEventId.ACT_PIPE_DRIP, transform.position, 14.0f, 0, 0);
            }

            OnRefillProgressChanged?.Invoke(HoldProgressNormalized);

            if (ctx.EquippedItem is CanteenItem c && c.TickRefill(dt))
            {
                OnInteractComplete(ctx);
            }
            else if (ctx.EquippedItem is WorldItemPickup p && _holdProgressSec >= HoldDurationSec)
            {
                p.RefillFull();
                OnInteractComplete(ctx);
            }
        }

        public void OnInteractComplete(PlayerContext ctx)
        {
            _holdProgressSec = 0f;
            OnRefillProgressChanged?.Invoke(0f);
            SetState(LeakingPipeState.Active);
        }

        public void OnInteractCancel(PlayerContext ctx)
        {
            if (ctx?.EquippedItem is CanteenItem c) c.CancelRefill();
            _holdProgressSec = 0f;
            OnRefillProgressChanged?.Invoke(0f);
            SetState(LeakingPipeState.Active);
        }

        private void SetState(LeakingPipeState next)
        {
            if (_state == next) return;
            _state = next;
            OnStateChanged?.Invoke(_state);
        }
    }
}
