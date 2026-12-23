using UnityEngine;

namespace Klaxon.Acoustics
{
    public enum AcousticEventId
    {
        ACT_FOOTSTEP_WALK,
        ACT_FOOTSTEP_SPRINT,
        ACT_DOLLY_SQUEAK,
        ACT_DOLLY_WALL_SCRAPE,
        ACT_DOLLY_DROP,
        ACT_CANTEEN_STEAM,
        ACT_PIPE_DRIP,
        ACT_GREASE_APPLY,
        ACT_CO2_BLAST,
        ACT_FLARE_HISS,
        ACT_TIMER_RING,
        ACT_PATCH_BURNOUT,
        ACT_VIAL_SHATTER,
        ACT_BLAST_DOOR_WHEEL,
        ACT_KLAXON_SIREN,
        ACT_PLAYER_VOICE
    }

    public readonly struct AcousticEvent
    {
        public readonly AcousticEventId Id;
        public readonly Vector3 Position;
        public readonly float BaseRadiusM;
        public readonly int DecoyPriority;
        public readonly ulong SourceNetId;
        public readonly float TimestampSec;

        public AcousticEvent(
            AcousticEventId id,
            Vector3 position,
            float baseRadiusM,
            int decoyPriority = 0,
            ulong sourceNetId = 0,
            float timestampSec = 0f)
        {
            Id = id;
            Position = position;
            BaseRadiusM = baseRadiusM;
            DecoyPriority = decoyPriority;
            SourceNetId = sourceNetId;
            TimestampSec = timestampSec;
        }
    }

    public interface IAcousticEmitter
    {
        void Emit(AcousticEventId id, Vector3 pos, float radiusM, int decoyPriority = 0, ulong sourceNetId = 0);
    }

    public interface IAcousticListener
    {
        void OnAcousticEvent(in AcousticEvent evt);
    }
}
