using Klaxon.Settings;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Exterior -> Interior bunker atmosphere trigger placed inside the Entry Blast Door threshold.
    /// Crossing inside smoothly drops ambient intensity/tint and tightens fog so sky light never leaks
    /// into the underground bunker, leaving pitch-dark pockets between flickering fluorescent tubes.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class AtmosphereZoneTrigger : MonoBehaviour
    {
        [SerializeField] private bool isInteriorZone = true;
        [SerializeField] private BunkerAtmosphereController atmosphere;

        private void Awake()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
            atmosphere?.SetInteriorFactor(isInteriorZone ? 1f : 0f);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Player") || !isInteriorZone) return;
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
            // Only revert to exterior twilight when exiting back out toward -Z (the approach pad)!
            if (other.transform.position.z < transform.position.z)
            {
                atmosphere?.SetInteriorFactor(0f);
            }
        }
    }
}
