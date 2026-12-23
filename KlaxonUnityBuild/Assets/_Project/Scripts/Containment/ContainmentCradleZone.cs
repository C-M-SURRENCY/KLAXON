using System;
using Klaxon.BombDolly;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Act 2 Containment Room bomb cradle trigger zone.
    /// Split into its own matching .cs file so Unity serializes scene references cleanly.
    /// </summary>
    public sealed class ContainmentCradleZone : MonoBehaviour
    {
        public event Action<BombDollyController> OnBombEnteredCradle;
        public bool HasBomb { get; private set; }

        private void OnTriggerEnter(Collider other)
        {
            if (HasBomb) return;
            BombDollyController dolly = other.GetComponentInParent<BombDollyController>();
            if (dolly != null)
            {
                HasBomb = true;
                OnBombEnteredCradle?.Invoke(dolly);
            }
        }

        public void ResetCradle() => HasBomb = false;
    }
}
