using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Build-safe loader for saved URP Particle &amp; VFX Material assets under Resources/VFX/.
    /// Eliminates runtime Shader.Find("Universal Render Pipeline/Particles/Unlit") calls that get
    /// stripped to bright purple/magenta in standalone Windows Mono (.exe) &amp; macOS IL2CPP (.app) builds.
    /// </summary>
    public static class KlaxonVfxMaterials
    {
        private static Material _corditeSmoke;
        private static Material _impactSparks;
        private static Material _steamPuff;
        private static Material _dustPuff;
        private static Material _dustMotes;
        private static Material _waterSpray;
        private static Material _slapSparks;
        private static Material _emberGlow;
        private static Material _flashlightBeam;
        private static Material _tracerLine;

        public static Material CorditeSmoke => _corditeSmoke != null ? _corditeSmoke : (_corditeSmoke = Load("VFX/Mat_VFX_CorditeSmoke"));
        public static Material ImpactSparks => _impactSparks != null ? _impactSparks : (_impactSparks = Load("VFX/Mat_VFX_ImpactSparks"));
        public static Material SteamPuff => _steamPuff != null ? _steamPuff : (_steamPuff = Load("VFX/Mat_VFX_SteamPuff"));
        public static Material DustPuff => _dustPuff != null ? _dustPuff : (_dustPuff = Load("VFX/Mat_VFX_DustPuff"));
        public static Material DustMotes => _dustMotes != null ? _dustMotes : (_dustMotes = Load("VFX/Mat_VFX_DustMotes"));
        public static Material WaterSpray => _waterSpray != null ? _waterSpray : (_waterSpray = Load("VFX/Mat_VFX_WaterSpray"));
        public static Material SlapSparks => _slapSparks != null ? _slapSparks : (_slapSparks = Load("VFX/Mat_VFX_SlapSparks"));
        public static Material EmberGlow => _emberGlow != null ? _emberGlow : (_emberGlow = Load("VFX/Mat_VFX_EmberGlow"));
        public static Material FlashlightBeam => _flashlightBeam != null ? _flashlightBeam : (_flashlightBeam = Load("VFX/Mat_VFX_FlashlightBeam"));
        public static Material TracerLine => _tracerLine != null ? _tracerLine : (_tracerLine = Load("VFX/Mat_VFX_TracerLine"));

        private static Material Load(string path)
        {
            Material m = Resources.Load<Material>(path);
            if (m == null)
            {
                Debug.LogWarning($"[KLAXON VFX] Missing saved material '{path}'. Run KLAXON/VFX/Build VFX Materials & Always-Included Shaders.");
            }

            return m;
        }
    }
}
