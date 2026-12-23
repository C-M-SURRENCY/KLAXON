using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Zero-allocation forgiving input buffer (Celeste / ULTRAKILL feel).
    /// Default 0.10s window keeps slightly early [E], Handbrake, Jump, or [V] presses crisp.
    /// </summary>
    public struct InputBuffer
    {
        public const float DefaultWindowSec = 0.10f;
        private float _remaining;

        public bool IsBuffered => _remaining > 0f;

        public void Press(float windowSec = DefaultWindowSec)
        {
            _remaining = Mathf.Max(_remaining, windowSec);
        }

        public void Tick(float dt)
        {
            if (_remaining > 0f)
            {
                _remaining = Mathf.Max(0f, _remaining - dt);
            }
        }

        public bool TryConsume()
        {
            if (_remaining <= 0f) return false;
            _remaining = 0f;
            return true;
        }

        public void Clear()
        {
            _remaining = 0f;
        }
    }
}
