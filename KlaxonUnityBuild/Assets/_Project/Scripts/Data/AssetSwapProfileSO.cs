using UnityEngine;

namespace Klaxon.Data
{
    [CreateAssetMenu(fileName = "AssetSwapProfile", menuName = "Klaxon/Asset Swap Profile")]
    public sealed class AssetSwapProfileSO : ScriptableObject
    {
        [Header("Human-Authored Prefabs (Valve Jan 2026 Policy)")]
        [SerializeField] private GameObject eodSuitPrefab;
        [SerializeField] private GameObject bombDollyPrefab;
        [SerializeField] private GameObject geigerHunterPrefab;

        [Header("Human-Authored Audio Clips")]
        [SerializeField] private AudioClip klaxonSirenClip;
        [SerializeField] private AudioClip[] geigerClicks;

        public GameObject EodSuitPrefab => eodSuitPrefab;
        public GameObject BombDollyPrefab => bombDollyPrefab;
        public GameObject GeigerHunterPrefab => geigerHunterPrefab;
        public AudioClip KlaxonSirenClip => klaxonSirenClip;
        public AudioClip[] GeigerClicks => geigerClicks;
    }
}
