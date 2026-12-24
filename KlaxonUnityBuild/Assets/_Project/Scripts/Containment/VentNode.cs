using System.Collections.Generic;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Connected wall/ceiling ventilation grate node used by GeigerHunterAI's Vent-Stalking Director.
    /// - Forms a lightweight runtime adjacency graph so the Hunter travels overhead behind walls/ceilings,
    ///   emitting muffled duct rattles along connected edges before emerging from a DIFFERENT vent 8–22m away.
    /// - Supports optional BreakableVentGrate (starting giant grate) and hinged louver flap animation.
    /// - All AudioSources routed through KlaxonMixer.SFX.
    /// </summary>
    public sealed class VentNode : MonoBehaviour
    {
        private static readonly List<VentNode> AllNodes = new List<VentNode>(16);
        public static IReadOnlyList<VentNode> ActiveRegistry => AllNodes;

        [Header("Node Metadata")]
        [SerializeField] private int ventId;
        [SerializeField] private Vector2Int gridCell;
        [SerializeField] private bool isStartingBreakableGrate;
        [SerializeField] private bool isCeilingVent;
        [SerializeField] private float spineDepthPct;
        [SerializeField] private Vector3 exitOutwardDir = Vector3.forward;
        [SerializeField] private Vector3 entryOffsetLocal = new Vector3(0f, 0f, 1.35f);
        [SerializeField] private Vector3 insideOffsetLocal = new Vector3(0f, 0f, -1.10f);
        [SerializeField] private BreakableVentGrate breakableGrate;
        [SerializeField] private Transform louverFlap;
        [SerializeField] private List<VentNode> neighbors = new List<VentNode>();

        private AudioSource _sfxSource;
        private AudioClip _louverPopClip;
        private AudioClip _ductThumpClip;
        private ParticleSystem _dustPs;
        private Quaternion _louverClosedRot;
        private float _louverOpenTimer;

        public int VentId => ventId;
        public Vector2Int GridCell => gridCell;
        public bool IsStartingBreakableGrate => isStartingBreakableGrate;
        public bool IsCeilingVent => isCeilingVent;
        public float SpineDepthPct => spineDepthPct;
        public Vector3 ExitOutwardDir => exitOutwardDir.sqrMagnitude > 0.001f ? exitOutwardDir.normalized : transform.forward;
        public Vector3 EntryPosition => transform.TransformPoint(entryOffsetLocal);
        public Vector3 InsidePosition => transform.TransformPoint(insideOffsetLocal);
        public BreakableVentGrate BreakableGrate => breakableGrate;
        public List<VentNode> Neighbors => neighbors;

        private void OnEnable()
        {
            if (!AllNodes.Contains(this)) AllNodes.Add(this);
        }

        private void OnDisable()
        {
            AllNodes.Remove(this);
        }

        private void Awake()
        {
            if (louverFlap != null) _louverClosedRot = louverFlap.localRotation;
            EnsureAudioAndVfx();
        }

        private void OnDestroy()
        {
            if (_louverPopClip != null) Destroy(_louverPopClip);
            if (_ductThumpClip != null) Destroy(_ductThumpClip);
        }

        public void Configure(
            int id,
            Vector2Int cell,
            bool startingGrate,
            bool ceilingVent,
            Vector3 outwardWorldDir,
            Vector3 entryLocal,
            Vector3 insideLocal,
            BreakableVentGrate grate = null,
            Transform louver = null,
            float depthPct = 0f)
        {
            ventId = id;
            gridCell = cell;
            isStartingBreakableGrate = startingGrate;
            isCeilingVent = ceilingVent;
            spineDepthPct = Mathf.Clamp01(depthPct);
            exitOutwardDir = outwardWorldDir.sqrMagnitude > 0.001f ? outwardWorldDir.normalized : Vector3.forward;
            entryOffsetLocal = entryLocal;
            insideOffsetLocal = insideLocal;
            breakableGrate = grate;
            louverFlap = louver;
            if (louverFlap != null) _louverClosedRot = louverFlap.localRotation;
        }

        public void SetNeighbors(List<VentNode> connected)
        {
            neighbors.Clear();
            if (connected == null) return;
            for (int i = 0; i < connected.Count; i++)
            {
                if (connected[i] != null && connected[i] != this && !neighbors.Contains(connected[i]))
                {
                    neighbors.Add(connected[i]);
                }
            }
        }

        public void PlayLouverPop(float volume = 0.85f)
        {
            _louverOpenTimer = 3.2f;
            if (_dustPs != null) _dustPs.Emit(22);
            if (_sfxSource != null && _louverPopClip != null)
            {
                _sfxSource.pitch = Random.Range(0.90f, 1.12f);
                _sfxSource.PlayOneShot(_louverPopClip, Mathf.Clamp01(volume));
            }
        }

        public void EmitDuctThump(float volume = 0.45f)
        {
            if (_sfxSource != null && _ductThumpClip != null)
            {
                _sfxSource.pitch = Random.Range(0.76f, 1.04f);
                _sfxSource.PlayOneShot(_ductThumpClip, Mathf.Clamp01(volume));
            }
        }

        private void Update()
        {
            if (louverFlap == null) return;
            if (_louverOpenTimer > 0f)
            {
                _louverOpenTimer -= Time.deltaTime;
                float targetAng = _louverOpenTimer > 0.8f ? -72f : 0f;
                louverFlap.localRotation = Quaternion.Slerp(
                    louverFlap.localRotation,
                    _louverClosedRot * Quaternion.Euler(targetAng, 0f, 0f),
                    Time.deltaTime * (targetAng < -1f ? 14f : 2.5f));
            }
        }

        public static VentNode FindNearest(Vector3 worldPos, bool allowStarting = true)
        {
            VentNode best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < AllNodes.Count; i++)
            {
                VentNode n = AllNodes[i];
                if (n == null) continue;
                if (!allowStarting && n.isStartingBreakableGrate) continue;
                float d = (n.EntryPosition - worldPos).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = n;
                }
            }

            return best;
        }

        /// <summary>
        /// Selects a safe re-emergence vent node:
        /// - Hard-excludes Entry Safe Zone (exterior truck pad, Entry Blast Door z=-4.5, and Vestibule &lt; 18m).
        /// - Hard-excludes ANY vent within &lt; 14m of ANY living player (zero cheap spawn/ambush pops!).
        /// - Returns null if no vent satisfies the hard safety rules so the Hunter waits slightly longer in vents.
        /// </summary>
        public static VentNode FindEmergenceCandidate(
            Vector3 dollyPos,
            Vector3 playerPos,
            Vector3 playerForward,
            float minDistM,
            float maxDistM,
            VentNode excludeNode)
        {
            if (AllNodes.Count == 0) return null;

            const float EntrySafeRadiusM = 18.0f;
            const float MinPlayerSafeDistM = 14.0f;
            Vector3 entryBlastDoorPos = new Vector3(0f, 0f, -4.5f);

            // Gather all living player positions (solo + multiplayer)
            var livingPositions = new List<Vector3>(4);
            livingPositions.Add(playerPos);
            GameObject[] playerObjs = GameObject.FindGameObjectsWithTag("Player");
            for (int i = 0; i < playerObjs.Length; i++)
            {
                if (playerObjs[i] != null && playerObjs[i].activeInHierarchy)
                {
                    livingPositions.Add(playerObjs[i].transform.position);
                }
            }

            VentNode bestOutOfSight = null;
            float bestScore = float.MinValue;
            VentNode bestSafeFallback = null;
            float bestFallbackScore = float.MinValue;
            Vector3 pFwd = new Vector3(playerForward.x, 0f, playerForward.z);
            if (pFwd.sqrMagnitude > 0.001f) pFwd.Normalize();

            for (int i = 0; i < AllNodes.Count; i++)
            {
                VentNode n = AllNodes[i];
                if (n == null) continue;
                if (AllNodes.Count > 1 && n == excludeNode) continue;

                // Hard Entry Safe Zone rejection (truck pad, Entry Blast Door & Vestibule <18m!)
                float distEntry = Vector3.Distance(new Vector3(n.EntryPosition.x, 0f, n.EntryPosition.z), entryBlastDoorPos);
                if (distEntry < EntrySafeRadiusM) continue;

                // Hard >=14m clearance from ANY living player!
                bool tooCloseToAnyPlayer = false;
                for (int p = 0; p < livingPositions.Count; p++)
                {
                    if (Vector3.Distance(n.EntryPosition, livingPositions[p]) < MinPlayerSafeDistM)
                    {
                        tooCloseToAnyPlayer = true;
                        break;
                    }
                }
                if (tooCloseToAnyPlayer) continue;

                float distDolly = Vector3.Distance(n.EntryPosition, dollyPos);
                bool inBand = distDolly >= Mathf.Max(MinPlayerSafeDistM, minDistM) && distDolly <= Mathf.Max(maxDistM, 28.0f);

                Vector3 toVent = n.EntryPosition - playerPos;
                toVent.y = 0f;
                float dot = (pFwd.sqrMagnitude > 0.001f && toVent.sqrMagnitude > 0.01f)
                    ? Vector3.Dot(pFwd, toVent.normalized)
                    : -1f;

                bool behindOrOccluded = dot < 0.35f;
                if (!behindOrOccluded && toVent.magnitude > 1.0f)
                {
                    if (Physics.Linecast(playerPos + Vector3.up * 1.45f, n.EntryPosition + Vector3.up * 1.1f, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider != null && !hit.collider.transform.IsChildOf(n.transform) && !hit.collider.CompareTag("Player"))
                        {
                            behindOrOccluded = true;
                        }
                    }
                }

                float targetCenter = (Mathf.Max(MinPlayerSafeDistM, minDistM) + Mathf.Max(maxDistM, 28.0f)) * 0.5f;
                float score = -Mathf.Abs(distDolly - targetCenter) + (behindOrOccluded ? 10f : 0f) + Random.Range(-1.5f, 1.5f);

                if (inBand && behindOrOccluded && score > bestScore)
                {
                    bestScore = score;
                    bestOutOfSight = n;
                }

                if (score > bestFallbackScore)
                {
                    bestFallbackScore = score;
                    bestSafeFallback = n;
                }
            }

            return bestOutOfSight != null ? bestOutOfSight : bestSafeFallback;
        }

        private void EnsureAudioAndVfx()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f;
            _sfxSource.minDistance = 2.5f;
            _sfxSource.maxDistance = 32f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1900 + ventId * 37);

            // Metallic louver pop / clatter
            int pLen = (int)(sr * 0.55f);
            float[] pBuf = new float[pLen];
            float lp = 0f;
            for (int i = 0; i < pLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.28f);
                float bang = Mathf.Sin(t * Mathf.PI * 2f * 92f) * Mathf.Exp(-t * 15f) * 0.75f;
                float rattle = (Mathf.Sin(t * Mathf.PI * 2f * 610f) * 0.35f + lp * 0.65f) * Mathf.Exp(-t * 6.5f) * (0.65f + 0.35f * Mathf.Sin(t * 78f));
                pBuf[i] = Mathf.Clamp(bang + rattle * 0.7f, -1f, 1f);
            }

            _louverPopClip = AudioClip.Create($"Greybox_VentPop_{ventId}", pLen, 1, sr, false);
            _louverPopClip.SetData(pBuf, 0);

            // Muffled overhead sheet-metal duct thump
            int tLen = (int)(sr * 0.38f);
            float[] tBuf = new float[tLen];
            float tlp = 0f;
            for (int i = 0; i < tLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                tlp = Mathf.Lerp(tlp, n, 0.12f);
                float hollow = Mathf.Sin(t * Mathf.PI * 2f * 62f) * Mathf.Exp(-t * 11f) * 0.85f;
                float flex = tlp * Mathf.Exp(-t * 7f) * 0.45f;
                tBuf[i] = Mathf.Clamp(hollow + flex, -1f, 1f);
            }

            _ductThumpClip = AudioClip.Create($"Greybox_DuctThump_{ventId}", tLen, 1, sr, false);
            _ductThumpClip.SetData(tBuf, 0);

            GameObject dGo = new GameObject("VentDustPuffs");
            dGo.transform.SetParent(transform, false);
            dGo.transform.localPosition = new Vector3(0f, isCeilingVent ? -0.15f : 0.7f, 0.2f);
            _dustPs = dGo.AddComponent<ParticleSystem>();
            var dm = _dustPs.main;
            dm.playOnAwake = false;
            dm.loop = false;
            dm.maxParticles = 32;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.1f);
            dm.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.46f);
            dm.startColor = new Color(0.56f, 0.58f, 0.56f, 0.36f);
            dm.gravityModifier = 0.22f;
            var em = _dustPs.emission;
            em.enabled = false;
            if (KlaxonVfxMaterials.DustPuff != null)
            {
                dGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.DustPuff;
            }
        }
    }
}
