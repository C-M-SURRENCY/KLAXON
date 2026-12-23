using System;

namespace Klaxon.Core
{
    /// <summary>
    /// Compact, network-ready character customization state (6 bytes).
    /// Replicated across FishNet via SyncVar&lt;CharacterAppearanceState&gt; and persisted to klaxon_appearance.json.
    /// </summary>
    [Serializable]
    public struct CharacterAppearanceState : IEquatable<CharacterAppearanceState>
    {
        public byte helmetStyleIndex;   // 0..3
        public byte helmetColorIndex;   // 0..5
        public byte visorTintIndex;     // 0..3
        public byte suitColorIndex;     // 0..4
        public byte patchStyleIndex;    // 0..3
        public byte stencilNumber;      // 0..3 -> displays "01".."04"

        public static CharacterAppearanceState Default => new CharacterAppearanceState
        {
            helmetStyleIndex = 0,
            helmetColorIndex = 0,
            visorTintIndex = 0,
            suitColorIndex = 0,
            patchStyleIndex = 1,
            stencilNumber = 0
        };

        public CharacterAppearanceState Clamp(
            int helmetStyleCount,
            int helmetColorCount,
            int visorTintCount,
            int suitColorCount,
            int patchStyleCount)
        {
            return new CharacterAppearanceState
            {
                helmetStyleIndex = ClampByte(helmetStyleIndex, helmetStyleCount),
                helmetColorIndex = ClampByte(helmetColorIndex, helmetColorCount),
                visorTintIndex = ClampByte(visorTintIndex, visorTintCount),
                suitColorIndex = ClampByte(suitColorIndex, suitColorCount),
                patchStyleIndex = ClampByte(patchStyleIndex, patchStyleCount),
                stencilNumber = (byte)(stencilNumber % 4)
            };
        }

        private static byte ClampByte(byte val, int count)
        {
            if (count <= 1) return 0;
            return (byte)(val % count);
        }

        public bool Equals(CharacterAppearanceState other)
        {
            return helmetStyleIndex == other.helmetStyleIndex
                && helmetColorIndex == other.helmetColorIndex
                && visorTintIndex == other.visorTintIndex
                && suitColorIndex == other.suitColorIndex
                && patchStyleIndex == other.patchStyleIndex
                && stencilNumber == other.stencilNumber;
        }

        public override bool Equals(object obj) => obj is CharacterAppearanceState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + helmetStyleIndex;
                hash = hash * 31 + helmetColorIndex;
                hash = hash * 31 + visorTintIndex;
                hash = hash * 31 + suitColorIndex;
                hash = hash * 31 + patchStyleIndex;
                hash = hash * 31 + stencilNumber;
                return hash;
            }
        }

        public static bool operator ==(CharacterAppearanceState a, CharacterAppearanceState b) => a.Equals(b);
        public static bool operator !=(CharacterAppearanceState a, CharacterAppearanceState b) => !a.Equals(b);

        public string StencilDisplay => $"0{Math.Min(3, (int)stencilNumber) + 1}";
    }
}
