using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Builds bespoke, instantly recognizable multi-primitive low-poly URP placeholder models
    /// for all 18 buyable &amp; salvage items (plus junk doorstops), with fitted flat-resting colliders,
    /// realistic mass, ContinuousDynamic physics, and zero idle hover/spin.
    /// Shared across WorldItemFactory.Spawn, ProceduralBunkerRuntimeBuilder, KlaxonNetPrefabBuilder,
    /// FortunaSlotMachine prize drops, and GreyboxPlayerArms first-person held viewmodels!
    /// </summary>
    public static class WorldItemFactory
    {
        private static PhysicsMaterial _sharedItemPhysMat;

        private static PhysicsMaterial GetGroundedItemPhysMat()
        {
            if (_sharedItemPhysMat == null)
            {
                _sharedItemPhysMat = new PhysicsMaterial("KlaxonGroundedItem")
                {
                    dynamicFriction = 0.68f,
                    staticFriction = 0.74f,
                    bounciness = 0.10f,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }
            return _sharedItemPhysMat;
        }

        public static float GetItemMassKg(WorldItemKind kind) => kind switch
        {
            WorldItemKind.TelemetryCore => 6.0f,
            WorldItemKind.JunkOilDrum => 6.0f,
            WorldItemKind.JunkCinderblock => 4.8f,
            WorldItemKind.JunkWoodPallet => 4.4f,
            WorldItemKind.Co2Extinguisher => 3.6f,
            WorldItemKind.JunkAmmoCrate => 3.2f,
            WorldItemKind.JunkToolbox => 2.8f,
            WorldItemKind.GramophoneRadio => 2.6f,
            WorldItemKind.RubberDoorWedge => 2.2f,
            WorldItemKind.JunkExtinguisherShell => 2.2f,
            WorldItemKind.JunkWheelChock => 2.0f,
            WorldItemKind.WheelGrease => 1.6f,
            WorldItemKind.IsotopeVial => 1.5f,
            WorldItemKind.Canteen => 1.2f,
            WorldItemKind.NagantRevolver => 0.95f,
            WorldItemKind.FilmReel => 0.90f,
            WorldItemKind.SovietFlashlight => 0.85f,
            WorldItemKind.VodkaFlask => 0.80f,
            WorldItemKind.WindUpTimer => 0.75f,
            WorldItemKind.ThermiteFlare => 0.75f,
            WorldItemKind.CartBell => 0.65f,
            WorldItemKind.DuctTape => 0.55f,
            WorldItemKind.SignalFlare => 0.45f,
            WorldItemKind.CoolantPatch => 0.40f,
            WorldItemKind.ClassifiedDossier => 0.35f,
            _ => 1.0f
        };

        public static WorldItemPickup Spawn(WorldItemKind kind, Vector3 worldPos, Transform parent = null, bool startDynamic = true)
        {
            GameObject root = new GameObject($"Pickup_{kind}_Runtime");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.position = worldPos;

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            BuildItemVisualModel(kind, root.transform, sh, out Vector3 colliderSize, disableShadows: false);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = colliderSize;
            col.sharedMaterial = GetGroundedItemPhysMat();

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = !startDynamic;
            rb.mass = GetItemMassKg(kind);
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.65f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            WorldItemPickup pickup = root.AddComponent<WorldItemPickup>();
            pickup.Configure(kind, 500 + (int)kind);
            return pickup;
        }

        /// <summary>
        /// Constructs a distinctive, flat-resting low-poly placeholder model for any WorldItemKind.
        /// Safe in both Edit Mode (prefab building) and Play Mode (runtime drops &amp; FP held viewmodels).
        /// </summary>
        public static GameObject BuildItemVisualModel(
            WorldItemKind kind,
            Transform parent,
            Shader shader,
            out Vector3 colliderSize,
            bool disableShadows = false,
            float uniformScale = 1.0f)
        {
            Shader sh = shader ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (kind == WorldItemKind.NagantRevolver)
            {
                colliderSize = new Vector3(0.08f, 0.17f, 0.30f) * uniformScale;
                return BuildNagantM1895Model(parent, sh, out _, out _, out _, out _, out _, out _, out _, uniformScale, disableShadows);
            }

            GameObject model = new GameObject($"Model_{kind}");
            model.transform.SetParent(parent, false);
            model.transform.localScale = Vector3.one * uniformScale;
            Transform r = model.transform;

            // Saved textured Soviet-industrial URP materials (falls back safely only before builder runs)
            Material steel = KlaxonItemMaterials.ChippedSteel ?? MakeMat(sh, "Item_Steel", new Color(0.32f, 0.35f, 0.36f, 1f), 0.72f, 0.48f);
            Material darkIron = KlaxonItemMaterials.DarkIron ?? MakeMat(sh, "Item_DarkIron", new Color(0.11f, 0.12f, 0.13f, 1f), 0.68f, 0.34f);
            Material brass = KlaxonItemMaterials.BrushedBrass ?? MakeMat(sh, "Item_Brass", new Color(0.84f, 0.66f, 0.22f, 1f), 0.78f, 0.62f);
            Material olive = KlaxonItemMaterials.OliveEnamel ?? MakeMat(sh, "Item_Olive", new Color(0.24f, 0.30f, 0.20f, 1f), 0.18f, 0.28f);
            Material redPaint = KlaxonItemMaterials.RedEnamel ?? MakeMat(sh, "Item_Red", new Color(0.78f, 0.16f, 0.13f, 1f), 0.22f, 0.42f);
            Material hazard = KlaxonItemMaterials.HazardStripe ?? MakeMat(sh, "Item_Hazard", new Color(0.88f, 0.64f, 0.14f, 1f), 0.12f, 0.36f);
            Material cream = KlaxonItemMaterials.StenciledPaper ?? MakeMat(sh, "Item_Cream", new Color(0.82f, 0.78f, 0.66f, 1f), 0.04f, 0.22f);
            Material wood = KlaxonItemMaterials.SovietWood ?? MakeMat(sh, "Item_Wood", new Color(0.34f, 0.22f, 0.13f, 1f), 0.05f, 0.24f);

            switch (kind)
            {
                case WorldItemKind.RubberDoorWedge:
                {
                    Material rubber = KlaxonItemMaterials.KnurledRubber ?? MakeMat(sh, "Item_Rubber", new Color(0.09f, 0.095f, 0.10f, 1f), 0.06f, 0.16f);
                    // Angled thick matte-black/red striped triangular wedge block resting flat on floor!
                    AddPart(PrimitiveType.Cube, "Wedge_Base", r, new Vector3(0f, -0.025f, 0f), new Vector3(0.16f, 0.036f, 0.28f), Quaternion.identity, rubber, disableShadows);
                    AddPart(PrimitiveType.Cube, "Wedge_Slope", r, new Vector3(0f, 0.005f, -0.015f), new Vector3(0.156f, 0.042f, 0.25f), Quaternion.Euler(15f, 0f, 0f), rubber, disableShadows);
                    AddPart(PrimitiveType.Cube, "Wedge_Heel", r, new Vector3(0f, 0.026f, -0.105f), new Vector3(0.158f, 0.056f, 0.065f), Quaternion.identity, rubber, disableShadows);
                    AddPart(PrimitiveType.Cube, "Wedge_StripeA", r, new Vector3(0f, 0.029f, -0.02f), new Vector3(0.162f, 0.012f, 0.045f), Quaternion.Euler(15f, 0f, 0f), redPaint, disableShadows);
                    AddPart(PrimitiveType.Cube, "Wedge_StripeB", r, new Vector3(0f, 0.012f, +0.055f), new Vector3(0.162f, 0.012f, 0.045f), Quaternion.Euler(15f, 0f, 0f), redPaint, disableShadows);
                    colliderSize = new Vector3(0.18f, 0.10f, 0.30f);
                    break;
                }

                case WorldItemKind.CartBell:
                {
                    // Shiny curved brass dome bell on small steel clamp bracket + thumb-striker lever
                    AddPart(PrimitiveType.Cylinder, "Bell_BasePlate", r, new Vector3(0f, -0.028f, 0f), new Vector3(0.13f, 0.012f, 0.13f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Sphere, "Bell_BrassDome", r, new Vector3(0f, 0.006f, 0f), new Vector3(0.125f, 0.088f, 0.125f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Bell_TopNut", r, new Vector3(0f, 0.052f, 0f), new Vector3(0.026f, 0.008f, 0.026f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cube, "Bell_ClampArm", r, new Vector3(0f, -0.042f, -0.055f), new Vector3(0.042f, 0.028f, 0.065f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cube, "Bell_ThumbTab", r, new Vector3(0.072f, -0.012f, 0.028f), new Vector3(0.048f, 0.014f, 0.026f), Quaternion.Euler(0f, -24f, 0f), redPaint, disableShadows);
                    colliderSize = new Vector3(0.16f, 0.11f, 0.16f);
                    break;
                }

                case WorldItemKind.VodkaFlask:
                {
                    Material glass = KlaxonItemMaterials.TintedGlass ?? MakeMat(sh, "Item_VodkaGlass", new Color(0.68f, 0.78f, 0.74f, 1f), 0.15f, 0.90f);
                    // Squat amber/clear Soviet bottle lying neatly or standing stable, w/ cream label & red cap
                    AddPart(PrimitiveType.Cylinder, "Bottle_Body", r, new Vector3(0f, -0.018f, 0f), new Vector3(0.092f, 0.088f, 0.070f), Quaternion.identity, glass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Bottle_Label", r, new Vector3(0f, -0.016f, 0f), new Vector3(0.095f, 0.042f, 0.073f), Quaternion.identity, cream, disableShadows);
                    AddPart(PrimitiveType.Cube, "Bottle_RedStripe", r, new Vector3(0f, -0.016f, 0.037f), new Vector3(0.055f, 0.014f, 0.006f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Bottle_Shoulder", r, new Vector3(0f, 0.076f, 0f), new Vector3(0.056f, 0.022f, 0.052f), Quaternion.identity, glass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Bottle_Neck", r, new Vector3(0f, 0.106f, 0f), new Vector3(0.030f, 0.024f, 0.030f), Quaternion.identity, glass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Bottle_RedCap", r, new Vector3(0f, 0.132f, 0f), new Vector3(0.034f, 0.014f, 0.034f), Quaternion.identity, redPaint, disableShadows);
                    colliderSize = new Vector3(0.11f, 0.28f, 0.09f);
                    break;
                }

                case WorldItemKind.SovietFlashlight:
                {
                    Material lens = KlaxonItemMaterials.EmissiveLens ?? MakeEmissiveMat(sh, "Item_TorchLens", new Color(1.0f, 0.94f, 0.76f, 1f), 1.4f);
                    // Ribbed olive cylindrical heavy torch lying horizontal along +Z w/ flared bezel & lens!
                    AddPart(PrimitiveType.Cylinder, "Torch_Barrel", r, new Vector3(0f, 0f, -0.02f), new Vector3(0.058f, 0.115f, 0.058f), Quaternion.Euler(90f, 0f, 0f), olive, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Torch_GripRib1", r, new Vector3(0f, 0f, -0.07f), new Vector3(0.064f, 0.012f, 0.064f), Quaternion.Euler(90f, 0f, 0f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Torch_GripRib2", r, new Vector3(0f, 0f, -0.02f), new Vector3(0.064f, 0.012f, 0.064f), Quaternion.Euler(90f, 0f, 0f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Torch_Bezel", r, new Vector3(0f, 0f, +0.105f), new Vector3(0.086f, 0.028f, 0.086f), Quaternion.Euler(90f, 0f, 0f), steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Torch_Lens", r, new Vector3(0f, 0f, +0.132f), new Vector3(0.074f, 0.006f, 0.074f), Quaternion.Euler(90f, 0f, 0f), lens, disableShadows);
                    AddPart(PrimitiveType.Cube, "Torch_Switch", r, new Vector3(0f, 0.034f, +0.042f), new Vector3(0.018f, 0.014f, 0.036f), Quaternion.identity, redPaint, disableShadows);
                    colliderSize = new Vector3(0.10f, 0.10f, 0.28f);
                    break;
                }

                case WorldItemKind.SignalFlare:
                {
                    Material flareRed = KlaxonItemMaterials.ThermiteRed ?? MakeEmissiveMat(sh, "Item_SignalFlareRed", new Color(0.92f, 0.18f, 0.12f, 1f), 0.35f);
                    // Red cardboard tube resting horizontally w/ dark striker cap & ribbed hazard band
                    AddPart(PrimitiveType.Cylinder, "Flare_Tube", r, Vector3.zero, new Vector3(0.048f, 0.155f, 0.048f), Quaternion.Euler(90f, 0f, 0f), flareRed, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Flare_Band", r, new Vector3(0f, 0f, 0.03f), new Vector3(0.052f, 0.026f, 0.052f), Quaternion.Euler(90f, 0f, 0f), hazard, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Flare_Cap", r, new Vector3(0f, 0f, +0.155f), new Vector3(0.054f, 0.022f, 0.054f), Quaternion.Euler(90f, 0f, 0f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Flare_EndPlug", r, new Vector3(0f, 0f, -0.152f), new Vector3(0.050f, 0.012f, 0.050f), Quaternion.Euler(90f, 0f, 0f), cream, disableShadows);
                    colliderSize = new Vector3(0.08f, 0.08f, 0.34f);
                    break;
                }

                case WorldItemKind.DuctTape:
                {
                    Material silverTape = KlaxonItemMaterials.SilverTape ?? MakeMat(sh, "Item_DuctTape", new Color(0.64f, 0.67f, 0.69f, 1f), 0.35f, 0.56f);
                    // Chunky wide silver-grey tape roll lying flat w/ recessed dark cardboard inner core
                    AddPart(PrimitiveType.Cylinder, "Tape_RollOuter", r, Vector3.zero, new Vector3(0.165f, 0.036f, 0.165f), Quaternion.identity, silverTape, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Tape_CoreRing", r, Vector3.zero, new Vector3(0.088f, 0.038f, 0.088f), Quaternion.identity, wood, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Tape_CoreHole", r, Vector3.zero, new Vector3(0.068f, 0.040f, 0.068f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Tape_EdgeLip", r, new Vector3(0.082f, 0f, 0.018f), new Vector3(0.014f, 0.070f, 0.036f), Quaternion.Euler(0f, -18f, 0f), silverTape, disableShadows);
                    colliderSize = new Vector3(0.18f, 0.085f, 0.18f);
                    break;
                }

                case WorldItemKind.Canteen:
                {
                    Material flaskTeal = KlaxonItemMaterials.CanteenTeal ?? MakeMat(sh, "Item_CanteenMetal", new Color(0.24f, 0.38f, 0.34f, 1f), 0.44f, 0.36f);
                    // Curved rounded Soviet hip flask w/ canvas belt strap & chained screw cap
                    AddPart(PrimitiveType.Sphere, "Canteen_Body", r, new Vector3(0f, -0.01f, 0f), new Vector3(0.165f, 0.195f, 0.095f), Quaternion.identity, flaskTeal, disableShadows);
                    AddPart(PrimitiveType.Cube, "Canteen_BeltStrap", r, new Vector3(0f, -0.01f, 0f), new Vector3(0.172f, 0.042f, 0.098f), Quaternion.identity, wood, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Canteen_Neck", r, new Vector3(0f, 0.096f, 0f), new Vector3(0.040f, 0.018f, 0.040f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Canteen_Cap", r, new Vector3(0f, 0.118f, 0f), new Vector3(0.048f, 0.016f, 0.048f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cube, "Canteen_Chain", r, new Vector3(0.032f, 0.095f, 0f), new Vector3(0.012f, 0.052f, 0.012f), Quaternion.Euler(0f, 0f, -22f), steel, disableShadows);
                    colliderSize = new Vector3(0.18f, 0.25f, 0.11f);
                    break;
                }

                case WorldItemKind.WheelGrease:
                {
                    // Stout cylindrical yellow/black tin can w/ raised rim & thin angled pour spout
                    AddPart(PrimitiveType.Cylinder, "Grease_Can", r, new Vector3(0f, -0.01f, 0f), new Vector3(0.145f, 0.088f, 0.145f), Quaternion.identity, hazard, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Grease_LabelBand", r, new Vector3(0f, -0.01f, 0f), new Vector3(0.148f, 0.034f, 0.148f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Grease_Lid", r, new Vector3(0f, 0.080f, 0f), new Vector3(0.150f, 0.008f, 0.150f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Grease_Spout", r, new Vector3(0.036f, 0.118f, 0f), new Vector3(0.022f, 0.042f, 0.022f), Quaternion.Euler(0f, 0f, -24f), brass, disableShadows);
                    colliderSize = new Vector3(0.17f, 0.24f, 0.17f);
                    break;
                }

                case WorldItemKind.ThermiteFlare:
                {
                    Material thermMat = KlaxonItemMaterials.ThermiteRed ?? MakeEmissiveMat(sh, "Item_ThermiteBody", new Color(0.95f, 0.32f, 0.12f, 1f), 0.45f);
                    // Chunky metallic crimson/white hazard tube w/ wire stand legs resting horizontally!
                    AddPart(PrimitiveType.Cylinder, "Therm_Body", r, Vector3.zero, new Vector3(0.062f, 0.180f, 0.062f), Quaternion.Euler(90f, 0f, 0f), thermMat, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Therm_WhiteStripe", r, new Vector3(0f, 0f, -0.02f), new Vector3(0.065f, 0.038f, 0.065f), Quaternion.Euler(90f, 0f, 0f), cream, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Therm_Nozzle", r, new Vector3(0f, 0f, +0.185f), new Vector3(0.054f, 0.022f, 0.054f), Quaternion.Euler(90f, 0f, 0f), steel, disableShadows);
                    AddPart(PrimitiveType.Cube, "Therm_LegL", r, new Vector3(-0.042f, -0.028f, +0.08f), new Vector3(0.010f, 0.055f, 0.010f), Quaternion.Euler(0f, 0f, -26f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Therm_LegR", r, new Vector3(+0.042f, -0.028f, +0.08f), new Vector3(0.010f, 0.055f, 0.010f), Quaternion.Euler(0f, 0f, +26f), darkIron, disableShadows);
                    colliderSize = new Vector3(0.11f, 0.10f, 0.39f);
                    break;
                }

                case WorldItemKind.CoolantPatch:
                {
                    Material foil = KlaxonItemMaterials.ThermalFoil ?? MakeMat(sh, "Item_ThermalFoil", new Color(0.68f, 0.78f, 0.84f, 1f), 0.76f, 0.72f);
                    Material cryoBlue = KlaxonItemMaterials.CryoBlue ?? MakeEmissiveMat(sh, "Item_CryoBlue", new Color(0.18f, 0.76f, 0.92f, 1f), 0.45f);
                    // Flat square heavy foil/blue thermal pad packet resting flat w/ stamped red cross!
                    AddPart(PrimitiveType.Cube, "Patch_Pouch", r, Vector3.zero, new Vector3(0.22f, 0.032f, 0.20f), Quaternion.identity, foil, disableShadows);
                    AddPart(PrimitiveType.Cube, "Patch_Core", r, new Vector3(0f, 0.008f, 0f), new Vector3(0.17f, 0.024f, 0.15f), Quaternion.identity, cryoBlue, disableShadows);
                    AddPart(PrimitiveType.Cube, "Patch_CrossH", r, new Vector3(0f, 0.022f, 0f), new Vector3(0.095f, 0.006f, 0.026f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Cube, "Patch_CrossV", r, new Vector3(0f, 0.022f, 0f), new Vector3(0.026f, 0.006f, 0.095f), Quaternion.identity, redPaint, disableShadows);
                    colliderSize = new Vector3(0.24f, 0.06f, 0.22f);
                    break;
                }

                case WorldItemKind.WindUpTimer:
                {
                    // Chunky retro round steel kitchen/bomb timer w/ twin brass bells & red dial hand
                    AddPart(PrimitiveType.Cylinder, "Timer_Casing", r, Vector3.zero, new Vector3(0.150f, 0.036f, 0.150f), Quaternion.Euler(90f, 0f, 0f), steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Timer_DialFace", r, new Vector3(0f, 0f, +0.036f), new Vector3(0.125f, 0.006f, 0.125f), Quaternion.Euler(90f, 0f, 0f), cream, disableShadows);
                    AddPart(PrimitiveType.Cube, "Timer_Hand", r, new Vector3(0.015f, 0.015f, +0.044f), new Vector3(0.012f, 0.056f, 0.008f), Quaternion.Euler(0f, 0f, -35f), redPaint, disableShadows);
                    AddPart(PrimitiveType.Sphere, "Timer_BellL", r, new Vector3(-0.056f, 0.072f, 0f), new Vector3(0.056f, 0.048f, 0.056f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Sphere, "Timer_BellR", r, new Vector3(+0.056f, 0.072f, 0f), new Vector3(0.056f, 0.048f, 0.056f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Timer_Hammer", r, new Vector3(0f, 0.088f, 0f), new Vector3(0.018f, 0.022f, 0.018f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Timer_FootL", r, new Vector3(-0.045f, -0.074f, 0f), new Vector3(0.024f, 0.022f, 0.042f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Timer_FootR", r, new Vector3(+0.045f, -0.074f, 0f), new Vector3(0.024f, 0.022f, 0.042f), Quaternion.identity, darkIron, disableShadows);
                    colliderSize = new Vector3(0.17f, 0.19f, 0.10f);
                    break;
                }

                case WorldItemKind.GramophoneRadio:
                {
                    // Boxy walnut/steel vintage Soviet field radio w/ perforated grille, brass knobs & stub antenna
                    AddPart(PrimitiveType.Cube, "Radio_Box", r, Vector3.zero, new Vector3(0.28f, 0.19f, 0.17f), Quaternion.identity, wood, disableShadows);
                    AddPart(PrimitiveType.Cube, "Radio_Grille", r, new Vector3(-0.042f, 0.005f, +0.086f), new Vector3(0.155f, 0.135f, 0.012f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Radio_DialStrip", r, new Vector3(+0.082f, 0.045f, +0.086f), new Vector3(0.068f, 0.036f, 0.012f), Quaternion.identity, hazard, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Radio_KnobA", r, new Vector3(+0.065f, -0.032f, +0.092f), new Vector3(0.028f, 0.012f, 0.028f), Quaternion.Euler(90f, 0f, 0f), brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Radio_KnobB", r, new Vector3(+0.105f, -0.032f, +0.092f), new Vector3(0.028f, 0.012f, 0.028f), Quaternion.Euler(90f, 0f, 0f), brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Radio_Antenna", r, new Vector3(-0.115f, 0.195f, -0.04f), new Vector3(0.010f, 0.125f, 0.010f), Quaternion.Euler(0f, 0f, 8f), steel, disableShadows);
                    colliderSize = new Vector3(0.30f, 0.22f, 0.20f);
                    break;
                }

                case WorldItemKind.Co2Extinguisher:
                {
                    // Tall red steel pressure cylinder w/ brass valve, curved black hose & flared discharge horn!
                    AddPart(PrimitiveType.Cylinder, "Co2_Tank", r, new Vector3(0f, -0.03f, 0f), new Vector3(0.155f, 0.185f, 0.155f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Sphere, "Co2_Shoulder", r, new Vector3(0f, 0.155f, 0f), new Vector3(0.152f, 0.075f, 0.152f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Co2_Valve", r, new Vector3(0f, 0.212f, 0f), new Vector3(0.046f, 0.028f, 0.046f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cube, "Co2_Lever", r, new Vector3(-0.045f, 0.232f, 0f), new Vector3(0.105f, 0.018f, 0.024f), Quaternion.Euler(0f, 0f, -12f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Co2_Hose", r, new Vector3(0.085f, 0.165f, 0.03f), new Vector3(0.022f, 0.085f, 0.022f), Quaternion.Euler(24f, 0f, -34f), darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Co2_Horn", r, new Vector3(0.115f, 0.125f, 0.095f), new Vector3(0.068f, 0.065f, 0.068f), Quaternion.Euler(78f, 18f, 0f), darkIron, disableShadows);
                    colliderSize = new Vector3(0.22f, 0.46f, 0.22f);
                    break;
                }

                case WorldItemKind.FilmReel:
                {
                    // Flat perforated grey steel cinema film canister/spool resting flat on ground!
                    AddPart(PrimitiveType.Cylinder, "Reel_DiscBot", r, new Vector3(0f, -0.020f, 0f), new Vector3(0.24f, 0.008f, 0.24f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_FilmTape", r, Vector3.zero, new Vector3(0.20f, 0.018f, 0.20f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_DiscTop", r, new Vector3(0f, +0.020f, 0f), new Vector3(0.24f, 0.008f, 0.24f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_Hub", r, Vector3.zero, new Vector3(0.065f, 0.026f, 0.065f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_HoleA", r, new Vector3(0.072f, +0.025f, 0f), new Vector3(0.044f, 0.004f, 0.044f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_HoleB", r, new Vector3(-0.072f, +0.025f, 0f), new Vector3(0.044f, 0.004f, 0.044f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Reel_HoleC", r, new Vector3(0f, +0.025f, 0.072f), new Vector3(0.044f, 0.004f, 0.044f), Quaternion.identity, darkIron, disableShadows);
                    colliderSize = new Vector3(0.25f, 0.06f, 0.25f);
                    break;
                }

                case WorldItemKind.ClassifiedDossier:
                {
                    Material manila = KlaxonItemMaterials.DossierManila ?? MakeMat(sh, "Item_Manila", new Color(0.68f, 0.56f, 0.36f, 1f), 0.02f, 0.16f);
                    // Thick flat faded-manila folder tied with red string & stamped corner mark!
                    AddPart(PrimitiveType.Cube, "Dossier_Cover", r, Vector3.zero, new Vector3(0.24f, 0.026f, 0.31f), Quaternion.identity, manila, disableShadows);
                    AddPart(PrimitiveType.Cube, "Dossier_Pages", r, new Vector3(0.006f, 0f, 0f), new Vector3(0.228f, 0.020f, 0.295f), Quaternion.identity, cream, disableShadows);
                    AddPart(PrimitiveType.Cube, "Dossier_StringX", r, new Vector3(0f, 0.002f, 0f), new Vector3(0.246f, 0.030f, 0.012f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Cube, "Dossier_StringZ", r, new Vector3(0f, 0.002f, 0f), new Vector3(0.012f, 0.030f, 0.316f), Quaternion.identity, redPaint, disableShadows);
                    AddPart(PrimitiveType.Cube, "Dossier_RedStamp", r, new Vector3(-0.055f, 0.016f, 0.078f), new Vector3(0.085f, 0.004f, 0.036f), Quaternion.Euler(0f, -14f, 0f), redPaint, disableShadows);
                    colliderSize = new Vector3(0.25f, 0.05f, 0.32f);
                    break;
                }

                case WorldItemKind.IsotopeVial:
                {
                    Material isoCore = KlaxonItemMaterials.IsotopeGlow ?? MakeEmissiveMat(sh, "Item_IsoGlow", new Color(0.24f, 0.96f, 0.42f, 1f), 1.9f);
                    // Heavy brass/steel-capped thick glass vial with glowing phosphor-green core + guard struts
                    AddPart(PrimitiveType.Cylinder, "Iso_CoreGlow", r, Vector3.zero, new Vector3(0.056f, 0.105f, 0.056f), Quaternion.identity, isoCore, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Iso_CapBot", r, new Vector3(0f, -0.115f, 0f), new Vector3(0.095f, 0.026f, 0.095f), Quaternion.identity, brass, disableShadows);
                    AddPart(PrimitiveType.Cylinder, "Iso_CapTop", r, new Vector3(0f, +0.115f, 0f), new Vector3(0.095f, 0.026f, 0.095f), Quaternion.identity, brass, disableShadows);
                    for (int s = 0; s < 3; s++)
                    {
                        float ang = s * (Mathf.PI * 2f / 3f);
                        AddPart(PrimitiveType.Cylinder, $"Iso_Strut_{s}", r, new Vector3(Mathf.Cos(ang) * 0.042f, 0f, Mathf.Sin(ang) * 0.042f), new Vector3(0.012f, 0.112f, 0.012f), Quaternion.identity, steel, disableShadows);
                    }
                    colliderSize = new Vector3(0.11f, 0.28f, 0.11f);
                    break;
                }

                case WorldItemKind.TelemetryCore:
                {
                    Material coreOrange = KlaxonItemMaterials.OrangeArmor ?? MakeMat(sh, "Item_CoreOrange", new Color(0.90f, 0.44f, 0.10f, 1f), 0.32f, 0.44f);
                    Material coreLed = KlaxonItemMaterials.EmissiveAmber ?? MakeEmissiveMat(sh, "Item_CoreLed", new Color(1.0f, 0.72f, 0.18f, 1f), 1.6f);
                    // Chunky armored octagonal orange/black flight-recorder canister w/ dual carry handles!
                    AddPart(PrimitiveType.Cube, "Core_BoxA", r, Vector3.zero, new Vector3(0.32f, 0.24f, 0.30f), Quaternion.identity, coreOrange, disableShadows);
                    AddPart(PrimitiveType.Cube, "Core_BoxOct", r, Vector3.zero, new Vector3(0.30f, 0.22f, 0.30f), Quaternion.Euler(0f, 45f, 0f), coreOrange, disableShadows);
                    AddPart(PrimitiveType.Cube, "Core_ArmorBelt", r, Vector3.zero, new Vector3(0.35f, 0.07f, 0.33f), Quaternion.identity, darkIron, disableShadows);
                    AddPart(PrimitiveType.Cube, "Core_HandleL", r, new Vector3(-0.195f, 0.02f, 0f), new Vector3(0.036f, 0.045f, 0.16f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cube, "Core_HandleR", r, new Vector3(+0.195f, 0.02f, 0f), new Vector3(0.036f, 0.045f, 0.16f), Quaternion.identity, steel, disableShadows);
                    AddPart(PrimitiveType.Cube, "Core_StatusStrip", r, new Vector3(0f, 0.08f, +0.158f), new Vector3(0.14f, 0.026f, 0.012f), Quaternion.identity, coreLed, disableShadows);
                    colliderSize = new Vector3(0.42f, 0.28f, 0.36f);
                    break;
                }

                default:
                {
                    // Grounded bunker junk doorstops (cinderblock, toolbox, oil drum, wheel chock, ammo crate, wood pallet, empty tank)
                    Vector3 jScale = kind switch
                    {
                        WorldItemKind.JunkCinderblock => new Vector3(0.38f, 0.20f, 0.22f),
                        WorldItemKind.JunkToolbox => new Vector3(0.44f, 0.20f, 0.22f),
                        WorldItemKind.JunkOilDrum => new Vector3(0.44f, 0.64f, 0.44f),
                        WorldItemKind.JunkWheelChock => new Vector3(0.24f, 0.14f, 0.24f),
                        WorldItemKind.JunkAmmoCrate => new Vector3(0.44f, 0.24f, 0.28f),
                        WorldItemKind.JunkWoodPallet => new Vector3(0.64f, 0.12f, 0.48f),
                        WorldItemKind.JunkExtinguisherShell => new Vector3(0.16f, 0.40f, 0.16f),
                        _ => Vector3.one * 0.20f
                    };
                    Material jMat = kind == WorldItemKind.JunkToolbox ? redPaint
                        : kind == WorldItemKind.JunkWheelChock ? hazard
                        : kind == WorldItemKind.JunkAmmoCrate ? olive
                        : kind == WorldItemKind.JunkWoodPallet ? wood
                        : steel;
                    PrimitiveType pt = (kind == WorldItemKind.JunkOilDrum || kind == WorldItemKind.JunkExtinguisherShell)
                        ? PrimitiveType.Cylinder
                        : PrimitiveType.Cube;
                    Vector3 pScale = pt == PrimitiveType.Cylinder ? new Vector3(jScale.x, jScale.y * 0.5f, jScale.z) : jScale;
                    AddPart(pt, "JunkBody", r, Vector3.zero, pScale, Quaternion.identity, jMat, disableShadows);
                    if (kind == WorldItemKind.JunkToolbox || kind == WorldItemKind.JunkAmmoCrate)
                    {
                        AddPart(PrimitiveType.Cube, "JunkLatch", r, new Vector3(0f, jScale.y * 0.52f, 0f), new Vector3(jScale.x * 0.45f, 0.035f, 0.04f), Quaternion.identity, darkIron, disableShadows);
                    }
                    colliderSize = Vector3.Max(jScale * 1.04f, new Vector3(0.20f, 0.14f, 0.20f));
                    break;
                }
            }

            colliderSize *= uniformScale;
            return model;
        }

        /// <summary>
        /// Builds a sculpted, proportionally authentic Nagant M1895 7-shot gas-seal revolver
        /// using pure procedural URP primitives (zero AI art). Local +Z is muzzle forward, +Y up.
        /// Safe in both Edit Mode and Play Mode.
        /// </summary>
        public static GameObject BuildNagantM1895Model(
            Transform parent,
            Shader shader,
            out Transform cylinderPivot,
            out Transform hammerPivot,
            out Transform triggerPivot,
            out Renderer[] brassRims,
            out Renderer[] primerDiscs,
            out Transform muzzleTip,
            out Transform gasGapPoint,
            float uniformScale = 1.0f,
            bool disableShadows = false)
        {
            Shader sh = shader ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material bluedSteel = KlaxonItemMaterials.BluedSteel ?? MakeMat(sh, "Nagant_BluedSteel", new Color(0.30f, 0.34f, 0.40f, 1f), 0.56f, 0.58f);
            Material barrelHighlight = KlaxonItemMaterials.ChippedSteel ?? MakeMat(sh, "Nagant_SteelHi", new Color(0.38f, 0.42f, 0.48f, 1f), 0.52f, 0.64f);
            Material darkFlute = KlaxonItemMaterials.DarkIron ?? MakeMat(sh, "Nagant_DarkFlute", new Color(0.09f, 0.10f, 0.12f, 1f), 0.50f, 0.34f);
            Material walnut = KlaxonItemMaterials.SovietWood ?? MakeMat(sh, "Nagant_Walnut", new Color(0.28f, 0.13f, 0.07f, 1f), 0.0f, 0.24f);
            Material brass = KlaxonItemMaterials.NagantBrass ?? MakeMat(sh, "Nagant_Brass", new Color(0.96f, 0.78f, 0.24f, 1f), 0.68f, 0.68f);
            Material livePrimer = KlaxonItemMaterials.EmissiveAmber ?? MakeMat(sh, "Nagant_LivePrimer", new Color(1.0f, 0.62f, 0.26f, 1f), 0.65f, 0.66f);
            Material boreBlack = KlaxonItemMaterials.KnurledRubber ?? MakeMat(sh, "Nagant_Bore", new Color(0.02f, 0.02f, 0.025f, 1f), 0.15f, 0.05f);
            Material ivoryPip = KlaxonItemMaterials.EmissiveLens ?? MakeMat(sh, "Nagant_FrontPip", new Color(1.0f, 0.88f, 0.56f, 1f), 0.0f, 0.35f);

            GameObject model = new GameObject("NagantM1895_Sculpted");
            model.transform.SetParent(parent, false);
            model.transform.localScale = Vector3.one * uniformScale;
            Transform root = model.transform;

            AddPart(PrimitiveType.Cube, "Frame_Lower", root, new Vector3(0f, -0.008f, 0.026f), new Vector3(0.024f, 0.022f, 0.094f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_FrontBridge", root, new Vector3(0f, 0.022f, 0.068f), new Vector3(0.026f, 0.058f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_RecoilShieldBase", root, new Vector3(0f, 0.021f, -0.015f), new Vector3(0.031f, 0.058f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Frame_RecoilDome", root, new Vector3(0f, 0.022f, -0.010f), new Vector3(0.045f, 0.007f, 0.045f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_TopStrap", root, new Vector3(0f, 0.050f, 0.028f), new Vector3(0.020f, 0.0085f, 0.092f), Quaternion.identity, bluedSteel, disableShadows);

            AddPart(PrimitiveType.Cylinder, "Pin_L1", root, new Vector3(-0.013f, -0.006f, 0.010f), new Vector3(0.0055f, 0.002f, 0.0055f), Quaternion.Euler(0f, 0f, 90f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_R1", root, new Vector3(0.013f, -0.006f, 0.010f), new Vector3(0.0055f, 0.002f, 0.0055f), Quaternion.Euler(0f, 0f, 90f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_L2", root, new Vector3(-0.013f, 0.004f, -0.012f), new Vector3(0.006f, 0.002f, 0.006f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_R2", root, new Vector3(0.013f, 0.004f, -0.012f), new Vector3(0.006f, 0.002f, 0.006f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);

            AddPart(PrimitiveType.Cube, "RearSight_L", root, new Vector3(-0.0058f, 0.0568f, -0.012f), new Vector3(0.0046f, 0.0072f, 0.012f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "RearSight_R", root, new Vector3(0.0058f, 0.0568f, -0.012f), new Vector3(0.0046f, 0.0072f, 0.012f), Quaternion.identity, bluedSteel, disableShadows);

            AddPart(PrimitiveType.Cube, "Guard_Front", root, new Vector3(0f, -0.030f, 0.044f), new Vector3(0.009f, 0.026f, 0.007f), Quaternion.Euler(28f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Guard_Bottom", root, new Vector3(0f, -0.041f, 0.021f), new Vector3(0.009f, 0.0065f, 0.042f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Guard_Rear", root, new Vector3(0f, -0.029f, -0.002f), new Vector3(0.009f, 0.028f, 0.007f), Quaternion.Euler(-24f, 0f, 0f), bluedSteel, disableShadows);

            GameObject trigGo = new GameObject("TriggerPivot");
            trigGo.transform.SetParent(root, false);
            trigGo.transform.localPosition = new Vector3(0f, -0.015f, 0.022f);
            triggerPivot = trigGo.transform;
            AddPart(PrimitiveType.Cube, "TriggerBlade", triggerPivot, new Vector3(0f, -0.014f, -0.003f), new Vector3(0.0055f, 0.024f, 0.0085f), Quaternion.Euler(14f, 0f, 0f), darkFlute, disableShadows);

            AddPart(PrimitiveType.Cube, "Grip_Upper", root, new Vector3(0f, -0.026f, -0.036f), new Vector3(0.026f, 0.052f, 0.034f), Quaternion.Euler(27f, 0f, 0f), walnut, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_Mid", root, new Vector3(0f, -0.066f, -0.055f), new Vector3(0.028f, 0.056f, 0.038f), Quaternion.Euler(19f, 0f, 0f), walnut, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_Butt", root, new Vector3(0f, -0.102f, -0.067f), new Vector3(0.029f, 0.028f, 0.044f), Quaternion.Euler(10f, 0f, 0f), walnut, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_Backstrap", root, new Vector3(0f, -0.056f, -0.0715f), new Vector3(0.017f, 0.105f, 0.008f), Quaternion.Euler(19f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_BackstrapUpper", root, new Vector3(0f, -0.024f, -0.051f), new Vector3(0.016f, 0.048f, 0.008f), Quaternion.Euler(27f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_Frontstrap", root, new Vector3(0f, -0.064f, -0.039f), new Vector3(0.016f, 0.088f, 0.007f), Quaternion.Euler(19f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Grip_ButtCap", root, new Vector3(0f, -0.116f, -0.070f), new Vector3(0.030f, 0.008f, 0.046f), Quaternion.Euler(10f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Grip_EscutcheonL", root, new Vector3(-0.0145f, -0.064f, -0.054f), new Vector3(0.009f, 0.002f, 0.009f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Grip_EscutcheonR", root, new Vector3(0.0145f, -0.064f, -0.054f), new Vector3(0.009f, 0.002f, 0.009f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);
            AddPart(PrimitiveType.Cylinder, "LanyardRing", root, new Vector3(0f, -0.125f, -0.072f), new Vector3(0.016f, 0.0028f, 0.016f), Quaternion.Euler(0f, 0f, 90f), darkFlute, disableShadows);

            GameObject cylGo = new GameObject("GasSealCylinder");
            cylGo.transform.SetParent(root, false);
            cylGo.transform.localPosition = new Vector3(0f, 0.022f, 0.028f);
            cylinderPivot = cylGo.transform;

            AddPart(PrimitiveType.Cylinder, "CylinderBody", cylinderPivot, Vector3.zero, new Vector3(0.046f, 0.025f, 0.046f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "CylinderGasCollar", cylinderPivot, new Vector3(0f, 0f, 0.0255f), new Vector3(0.036f, 0.0045f, 0.036f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "CylinderArbor", cylinderPivot, new Vector3(0f, 0f, 0.002f), new Vector3(0.009f, 0.034f, 0.009f), Quaternion.Euler(90f, 0f, 0f), darkFlute, disableShadows);

            brassRims = new Renderer[7];
            primerDiscs = new Renderer[7];
            for (int i = 0; i < 7; i++)
            {
                float chamberAng = Mathf.PI * 0.5f - (i / 7f) * Mathf.PI * 2f;
                float cx = Mathf.Cos(chamberAng) * 0.0145f;
                float cy = Mathf.Sin(chamberAng) * 0.0145f;

                GameObject rim = AddPart(PrimitiveType.Cylinder, $"BrassRim_{i}", cylinderPivot, new Vector3(cx, cy, -0.026f), new Vector3(0.0112f, 0.0022f, 0.0112f), Quaternion.Euler(90f, 0f, 0f), brass, disableShadows);
                brassRims[i] = rim.GetComponent<Renderer>();

                GameObject primer = AddPart(PrimitiveType.Cylinder, $"Primer_{i}", cylinderPivot, new Vector3(cx, cy, -0.0282f), new Vector3(0.0052f, 0.0012f, 0.0052f), Quaternion.Euler(90f, 0f, 0f), livePrimer, disableShadows);
                primerDiscs[i] = primer.GetComponent<Renderer>();

                float fluteAng = chamberAng - (Mathf.PI / 7f);
                float fx = Mathf.Cos(fluteAng) * 0.0235f;
                float fy = Mathf.Sin(fluteAng) * 0.0235f;
                AddPart(PrimitiveType.Cylinder, $"Flute_{i}", cylinderPivot, new Vector3(fx, fy, 0.002f), new Vector3(0.0085f, 0.0165f, 0.0085f), Quaternion.Euler(90f, 0f, 0f), darkFlute, disableShadows);
            }

            AddPart(PrimitiveType.Cylinder, "ForcingCone", root, new Vector3(0f, 0.0365f, 0.079f), new Vector3(0.0225f, 0.009f, 0.0225f), Quaternion.Euler(90f, 0f, 0f), barrelHighlight, disableShadows);
            AddPart(PrimitiveType.Cube, "OctBarrel_A", root, new Vector3(0f, 0.0365f, 0.146f), new Vector3(0.0175f, 0.0175f, 0.132f), Quaternion.identity, barrelHighlight, disableShadows);
            AddPart(PrimitiveType.Cube, "OctBarrel_B", root, new Vector3(0f, 0.0365f, 0.146f), new Vector3(0.0175f, 0.0175f, 0.132f), Quaternion.Euler(0f, 0f, 45f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "MuzzleBore", root, new Vector3(0f, 0.0365f, 0.2125f), new Vector3(0.0092f, 0.0014f, 0.0092f), Quaternion.Euler(90f, 0f, 0f), boreBlack, disableShadows);

            AddPart(PrimitiveType.Cylinder, "EjectorHousing", root, new Vector3(0f, 0.0175f, 0.128f), new Vector3(0.0096f, 0.056f, 0.0096f), Quaternion.Euler(90f, 0f, 0f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cube, "BarrelBand", root, new Vector3(0f, 0.027f, 0.184f), new Vector3(0.016f, 0.026f, 0.010f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "EjectorTipKnob", root, new Vector3(0f, 0.0175f, 0.194f), new Vector3(0.012f, 0.0045f, 0.012f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);

            AddPart(PrimitiveType.Cube, "FrontSightBase", root, new Vector3(0f, 0.047f, 0.194f), new Vector3(0.0065f, 0.0055f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "FrontSightBlade", root, new Vector3(0f, 0.0545f, 0.196f), new Vector3(0.0034f, 0.013f, 0.011f), Quaternion.Euler(12f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "FrontSightPip", root, new Vector3(0f, 0.0575f, 0.1905f), new Vector3(0.0038f, 0.0040f, 0.0032f), Quaternion.identity, ivoryPip, disableShadows);

            GameObject hamGo = new GameObject("HammerPivot");
            hamGo.transform.SetParent(root, false);
            hamGo.transform.localPosition = new Vector3(0f, 0.024f, -0.021f);
            hammerPivot = hamGo.transform;
            AddPart(PrimitiveType.Cube, "HammerBody", hammerPivot, new Vector3(0f, 0.015f, -0.005f), new Vector3(0.0088f, 0.028f, 0.012f), Quaternion.Euler(-16f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "HammerSpur", hammerPivot, new Vector3(0f, 0.029f, -0.015f), new Vector3(0.0096f, 0.011f, 0.019f), Quaternion.Euler(-40f, 0f, 0f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cube, "HammerPin", hammerPivot, new Vector3(0f, 0.018f, 0.006f), new Vector3(0.0056f, 0.0065f, 0.011f), Quaternion.identity, darkFlute, disableShadows);

            GameObject muzzleGo = new GameObject("MuzzleTip");
            muzzleGo.transform.SetParent(root, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.0365f, 0.219f);
            muzzleTip = muzzleGo.transform;

            GameObject gapGo = new GameObject("GasGapPoint");
            gapGo.transform.SetParent(root, false);
            gapGo.transform.localPosition = new Vector3(0f, 0.0365f, 0.068f);
            gasGapPoint = gapGo.transform;

            return model;
        }

        private static Material MakeMat(Shader sh, string name, Color baseCol, float metallic, float smoothness)
        {
            Material m = new Material(sh) { name = name };
            m.SetColor("_BaseColor", baseCol);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private static Material MakeEmissiveMat(Shader sh, string name, Color baseCol, float emBoost)
        {
            Material m = MakeMat(sh, name, baseCol, 0.15f, 0.65f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", baseCol * emBoost);
            return m;
        }

        private static GameObject AddPart(
            PrimitiveType type, string name, Transform parent,
            Vector3 pos, Vector3 scale, Quaternion rot, Material mat, bool disableShadows)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            g.name = name;
            Collider c = g.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Object.Destroy(c);
                else Object.DestroyImmediate(c);
            }

            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            g.transform.localScale = scale;
            Renderer r = g.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                if (disableShadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return g;
        }
    }
}
