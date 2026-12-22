using Klaxon.Acoustics;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.AI
{
    public enum HunterState
    {
        Patrol,
        Investigate,
        Chase,
        DoorBanging,
        Stunned
    }

    /// <summary>
    /// Demo-active Blind Geiger / Noise Hunter AI implementing IAcousticListener.
    /// Prioritizes high-decoy acoustics (WindUpTimer=3 &gt; SignalFlare=2 &gt; Steam=1 &gt; Footsteps=0).
    /// Transitions: Patrol -&gt; Investigate -&gt; Chase -&gt; Act 2 DoorBanging -&gt; Stunned.
    /// SoloLooterPunisher and RadioImpostor remain strictly gated behind ENABLE_FULL_ROSTER.
    /// </summary>
    public sealed class GeigerHunterAI : MonoBehaviour, IAcousticListener
    {
        [Header("Movement & Hearing")]
        [SerializeField] private float patrolSpeedMps = 2.2f;
        [SerializeField] private float investigateSpeedMps = 3.6f;
        [SerializeField] private float chaseSpeedMps = 5.4f;
        [SerializeField] private float hearThreshold = 0.25f;
        [SerializeField] private float chaseDistanceM = 3.0f;
        [SerializeField] private float stunDurationSec = 2.0f;
        [SerializeField] private Transform[] patrolWaypoints;

        [Header("Human-Authored Visual Hook")]
        [SerializeField] private GameObject humanMeshSlot;
        [SerializeField] private Renderer sensorEyeRenderer;

        private HunterState _state = HunterState.Patrol;
        private Vector3 _investigateTarget;
        private int _investigatePriority = -1;
        private float _stateTimer;
        private int _waypointIdx;
        private float _geigerTickTimer;

        public HunterState State => _state;
        public Vector3 InvestigateTarget => _investigateTarget;

        private void OnEnable() => AcousticBus.Register(this);
        private void OnDisable() => AcousticBus.Unregister(this);

        public void SetPatrolWaypoints(Transform[] waypoints)
        {
            patrolWaypoints = waypoints;
        }

        public void OnAcousticEvent(in AcousticEvent evt)
        {
            if (_state == HunterState.Stunned)
            {
                return;
            }

            float intensity = AcousticBus.ComputeAttenuatedIntensity(in evt, transform.position, occludedWallCount: 0);
            if (intensity < hearThreshold)
            {
                return;
            }

            // Higher decoy priority always overrides lower priority (Timer > Flare > Steam > Footstep).
            if (_state != HunterState.Investigate || evt.DecoyPriority >= _investigatePriority || intensity > 0.72f)
            {
                _investigateTarget = new Vector3(evt.Position.x, transform.position.y, evt.Position.z);
                _investigatePriority = evt.DecoyPriority;
                _stateTimer = 4.0f;
                _state = intensity >= 0.80f && evt.DecoyPriority == 0 ? HunterState.Chase : HunterState.Investigate;
            }
        }

        public void ApplyStun(float sec = -1f)
        {
            _state = HunterState.Stunned;
            _stateTimer = sec > 0f ? sec : stunDurationSec;
        }

        public void NotifyBlockedBySealedDoor(Vector3 doorPos)
        {
            if (_state == HunterState.Chase || _state == HunterState.Investigate)
            {
                _state = HunterState.DoorBanging;
                _investigateTarget = doorPos;
                _stateTimer = 5.0f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _geigerTickTimer -= dt;
            if (_geigerTickTimer <= 0f)
            {
                _geigerTickTimer = _state == HunterState.Chase ? 0.14f : (_state == HunterState.Investigate ? 0.42f : 1.15f);
            }

            switch (_state)
            {
                case HunterState.Patrol:
                    TickPatrol(dt);
                    break;
                case HunterState.Investigate:
                    MoveToward(_investigateTarget, investigateSpeedMps, dt);
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f || Vector3.Distance(transform.position, _investigateTarget) < 1.2f)
                    {
                        _investigatePriority = -1;
                        _state = HunterState.Patrol;
                    }
                    break;
                case HunterState.Chase:
                    MoveToward(_investigateTarget, chaseSpeedMps, dt);
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f || Vector3.Distance(transform.position, _investigateTarget) > 18f)
                    {
                        _state = HunterState.Investigate;
                        _stateTimer = 3.5f;
                    }
                    break;
                case HunterState.DoorBanging:
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f)
                    {
                        _state = HunterState.Patrol;
                    }
                    break;
                case HunterState.Stunned:
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f)
                    {
                        _state = HunterState.Investigate;
                        _stateTimer = 2.5f;
                    }
                    break;
            }

            if (sensorEyeRenderer != null)
            {
                sensorEyeRenderer.material.color = _state switch
                {
                    HunterState.Chase => new Color(1f, 0.14f, 0.10f, 1f),
                    HunterState.DoorBanging => new Color(1f, 0.42f, 0.08f, 1f),
                    HunterState.Investigate => new Color(0.95f, 0.72f, 0.14f, 1f),
                    HunterState.Stunned => new Color(0.45f, 0.75f, 0.95f, 1f),
                    _ => new Color(0.75f, 0.18f, 0.18f, 1f)
                };
            }
        }

        private void TickPatrol(float dt)
        {
            if (patrolWaypoints == null || patrolWaypoints.Length == 0)
            {
                return;
            }

            Transform wp = patrolWaypoints[_waypointIdx % patrolWaypoints.Length];
            if (wp == null) return;
            MoveToward(wp.position, patrolSpeedMps, dt);
            if (Vector3.Distance(transform.position, wp.position) < 1.0f)
            {
                _waypointIdx = (_waypointIdx + 1) % patrolWaypoints.Length;
            }
        }

        private void MoveToward(Vector3 target, float speed, float dt)
        {
            Vector3 flat = new Vector3(target.x - transform.position.x, 0f, target.z - transform.position.z);
            float dist = flat.magnitude;
            if (dist < 0.15f) return;

            Vector3 dir = flat / dist;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.9f, dir, 1.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                transform.position += dir * (speed * dt);
            }

            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
        }
    }

#if ENABLE_FULL_ROSTER
    // Strictly excluded from June 2027 Demo build (INV-10).
    public sealed class SoloLooterPunisherAI : MonoBehaviour { }
    public sealed class RadioImpostorAI : MonoBehaviour { }
#endif
}
