using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Cached loader for saved procedural Soviet-industrial URP item materials under Resources/Items/.
    /// Ensures all 18 shipped items + Nagant M1895 + junk props render with crisp textured industrial
    /// surfaces (chipped steel, olive/red enamel, knurled rubber, brass, timber, stenciled paper)
    /// without untextured runtime Shader.Find clones.
    /// </summary>
    public static class KlaxonItemMaterials
    {
        private static Material _chippedSteel;
        private static Material _darkIron;
        private static Material _bluedSteel;
        private static Material _brushedBrass;
        private static Material _oliveEnamel;
        private static Material _redEnamel;
        private static Material _orangeArmor;
        private static Material _canteenTeal;
        private static Material _hazardStripe;
        private static Material _knurledRubber;
        private static Material _stenciledPaper;
        private static Material _dossierManila;
        private static Material _sovietWood;
        private static Material _tintedGlass;
        private static Material _thermalFoil;
        private static Material _silverTape;
        private static Material _isotopeGlow;
        private static Material _emissiveLens;
        private static Material _emissiveAmber;
        private static Material _cryoBlue;
        private static Material _thermiteRed;
        private static Material _nagantBrass;

        public static Material ChippedSteel => Get(ref _chippedSteel, "Items/Mat_Item_ChippedSteel");
        public static Material DarkIron => Get(ref _darkIron, "Items/Mat_Item_DarkIron");
        public static Material BluedSteel => Get(ref _bluedSteel, "Items/Mat_Item_BluedSteel");
        public static Material BrushedBrass => Get(ref _brushedBrass, "Items/Mat_Item_BrushedBrass");
        public static Material OliveEnamel => Get(ref _oliveEnamel, "Items/Mat_Item_OliveEnamel");
        public static Material RedEnamel => Get(ref _redEnamel, "Items/Mat_Item_RedEnamel");
        public static Material OrangeArmor => Get(ref _orangeArmor, "Items/Mat_Item_OrangeArmor");
        public static Material CanteenTeal => Get(ref _canteenTeal, "Items/Mat_Item_CanteenTeal");
        public static Material HazardStripe => Get(ref _hazardStripe, "Items/Mat_Item_HazardStripe");
        public static Material KnurledRubber => Get(ref _knurledRubber, "Items/Mat_Item_KnurledRubber");
        public static Material StenciledPaper => Get(ref _stenciledPaper, "Items/Mat_Item_StenciledPaper");
        public static Material DossierManila => Get(ref _dossierManila, "Items/Mat_Item_DossierManila");
        public static Material SovietWood => Get(ref _sovietWood, "Items/Mat_Item_SovietWood");
        public static Material TintedGlass => Get(ref _tintedGlass, "Items/Mat_Item_TintedGlass");
        public static Material ThermalFoil => Get(ref _thermalFoil, "Items/Mat_Item_ThermalFoil");
        public static Material SilverTape => Get(ref _silverTape, "Items/Mat_Item_SilverTape");
        public static Material IsotopeGlow => Get(ref _isotopeGlow, "Items/Mat_Item_IsotopeGlow");
        public static Material EmissiveLens => Get(ref _emissiveLens, "Items/Mat_Item_EmissiveLens");
        public static Material EmissiveAmber => Get(ref _emissiveAmber, "Items/Mat_Item_EmissiveAmber");
        public static Material CryoBlue => Get(ref _cryoBlue, "Items/Mat_Item_CryoBlue");
        public static Material ThermiteRed => Get(ref _thermiteRed, "Items/Mat_Item_ThermiteRed");
        public static Material NagantBrass => Get(ref _nagantBrass, "Items/Mat_Item_NagantBrass");

        private static Material Get(ref Material cache, string resPath)
        {
            if (cache == null)
            {
                cache = Resources.Load<Material>(resPath);
            }

            return cache;
        }
    }
}
