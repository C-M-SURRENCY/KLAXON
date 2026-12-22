using System;
using System.Collections.Generic;
using UnityEngine;

namespace Klaxon.Acoustics
{
    /// <summary>
    /// Centralized acoustic event bus implementing Section 6.5 attenuation math
    /// and a small event history buffer for HUD / PlayMode assertions.
    /// </summary>
    public static class AcousticBus
    {
        private const int MAX_RECENT_EVENTS = 16;

        private static readonly List<IAcousticListener> Listeners = new List<IAcousticListener>(16);
        private static readonly Queue<AcousticEvent> RecentEvents = new Queue<AcousticEvent>(MAX_RECENT_EVENTS);

        public static event Action<AcousticEvent> OnEventEmitted;

        public static IReadOnlyCollection<AcousticEvent> History => RecentEvents;

        public static void Register(IAcousticListener listener)
        {
            if (listener != null && !Listeners.Contains(listener))
            {
                Listeners.Add(listener);
            }
        }

        public static void Unregister(IAcousticListener listener)
        {
            if (listener != null)
            {
                Listeners.Remove(listener);
            }
        }

        public static void ClearHistory()
        {
            RecentEvents.Clear();
        }

        public static void ClearListeners()
        {
            Listeners.Clear();
        }

        public static void Emit(
            AcousticEventId id,
            Vector3 position,
            float baseRadiusM,
            int decoyPriority = 0,
            ulong sourceNetId = 0)
        {
            AcousticEvent evt = new AcousticEvent(id, position, baseRadiusM, decoyPriority, sourceNetId, Time.time);
            Emit(in evt);
        }

        public static void Emit(in AcousticEvent evt)
        {
            if (RecentEvents.Count >= MAX_RECENT_EVENTS)
            {
                RecentEvents.Dequeue();
            }

            RecentEvents.Enqueue(evt);

            for (int i = Listeners.Count - 1; i >= 0; i--)
            {
                IAcousticListener listener = Listeners[i];
                if (listener == null)
                {
                    Listeners.RemoveAt(i);
                    continue;
                }

                listener.OnAcousticEvent(in evt);
            }

            OnEventEmitted?.Invoke(evt);
        }

        /// <summary>
        /// Section 6.5 exact acoustic occlusion formula:
        /// raw = clamp01(1 - dist / radius)
        /// wallPenalty = 0.62 ^ occludedWallCount
        /// effective = raw * wallPenalty * (1 + 0.35 * decoyPriority)
        /// </summary>
        public static float ComputeAttenuatedIntensity(in AcousticEvent evt, Vector3 listenerPos, int occludedWallCount = 0)
        {
            if (evt.BaseRadiusM <= 0.001f)
            {
                return 0f;
            }

            float distanceM = Vector3.Distance(evt.Position, listenerPos);
            float raw = Mathf.Clamp01(1.0f - (distanceM / evt.BaseRadiusM));
            float wallPenalty = Mathf.Pow(0.62f, Mathf.Max(0, occludedWallCount));
            return raw * wallPenalty * (1.0f + 0.35f * evt.DecoyPriority);
        }
    }
}
