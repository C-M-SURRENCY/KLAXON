using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Runtime spawner for physical WorldItemPickup objects (used by Quartermaster delivery tray,
    /// TruckCargoCrate carry-over respawn, and PlayerInventory mission restore).
    /// Zero AI art — clean URP placeholder geometry matching Phase1 visuals.
    /// </summary>
    public static class WorldItemFactory
    {
        public static WorldItemPickup Spawn(WorldItemKind kind, Vector3 worldPos, Transform parent = null, bool startDynamic = true)
        {
            GameObject root = new GameObject($"Pickup_{kind}_Runtime");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.position = worldPos;

            Vector3 scale = kind switch
            {
                WorldItemKind.Canteen => new Vector3(0.18f, 0.24f, 0.12f),
                WorldItemKind.SignalFlare => new Vector3(0.08f, 0.34f, 0.08f),
                WorldItemKind.WindUpTimer => new Vector3(0.16f, 0.18f, 0.10f),
                WorldItemKind.WheelGrease => new Vector3(0.18f, 0.22f, 0.18f),
                WorldItemKind.CoolantPatch => new Vector3(0.22f, 0.18f, 0.06f),
                WorldItemKind.Co2Extinguisher => new Vector3(0.20f, 0.48f, 0.20f),
                WorldItemKind.FilmReel => new Vector3(0.24f, 0.24f, 0.06f),
                WorldItemKind.ClassifiedDossier => new Vector3(0.24f, 0.04f, 0.30f),
                WorldItemKind.IsotopeVial => new Vector3(0.10f, 0.28f, 0.10f),
                WorldItemKind.TelemetryCore => new Vector3(0.42f, 0.34f, 0.38f),
                WorldItemKind.RubberDoorWedge => new Vector3(0.24f, 0.10f, 0.32f),
                WorldItemKind.CartBell => new Vector3(0.14f, 0.10f, 0.14f),
                WorldItemKind.VodkaFlask => new Vector3(0.10f, 0.26f, 0.07f),
                WorldItemKind.SovietFlashlight => new Vector3(0.09f, 0.09f, 0.28f),
                WorldItemKind.DuctTape => new Vector3(0.18f, 0.08f, 0.18f),
                WorldItemKind.ThermiteFlare => new Vector3(0.09f, 0.38f, 0.09f),
                WorldItemKind.GramophoneRadio => new Vector3(0.30f, 0.22f, 0.20f),
                WorldItemKind.NagantRevolver => new Vector3(0.06f, 0.16f, 0.28f),
                WorldItemKind.JunkCinderblock => new Vector3(0.40f, 0.22f, 0.24f),
                WorldItemKind.JunkToolbox => new Vector3(0.46f, 0.22f, 0.24f),
                WorldItemKind.JunkOilDrum => new Vector3(0.48f, 0.68f, 0.48f),
                WorldItemKind.JunkWheelChock => new Vector3(0.28f, 0.16f, 0.26f),
                WorldItemKind.JunkAmmoCrate => new Vector3(0.46f, 0.26f, 0.30f),
                WorldItemKind.JunkWoodPallet => new Vector3(0.68f, 0.14f, 0.52f),
                WorldItemKind.JunkExtinguisherShell => new Vector3(0.18f, 0.42f, 0.18f),
                _ => Vector3.one * 0.20f
            };

            Color mainCol = kind switch
            {
                WorldItemKind.Canteen => new Color(0.32f, 0.56f, 0.68f, 1f),
                WorldItemKind.SignalFlare => new Color(0.92f, 0.22f, 0.14f, 1f),
                WorldItemKind.WindUpTimer => new Color(0.76f, 0.62f, 0.26f, 1f),
                WorldItemKind.WheelGrease => new Color(0.28f, 0.36f, 0.24f, 1f),
                WorldItemKind.CoolantPatch => new Color(0.24f, 0.78f, 0.88f, 1f),
                WorldItemKind.Co2Extinguisher => new Color(0.84f, 0.18f, 0.14f, 1f),
                WorldItemKind.FilmReel => new Color(0.18f, 0.19f, 0.20f, 1f),
                WorldItemKind.ClassifiedDossier => new Color(0.58f, 0.46f, 0.30f, 1f),
                WorldItemKind.IsotopeVial => new Color(0.28f, 0.90f, 0.40f, 1f),
                WorldItemKind.TelemetryCore => new Color(0.88f, 0.64f, 0.16f, 1f),
                WorldItemKind.RubberDoorWedge => new Color(0.16f, 0.16f, 0.17f, 1f),
                WorldItemKind.CartBell => new Color(0.82f, 0.66f, 0.22f, 1f),
                WorldItemKind.VodkaFlask => new Color(0.76f, 0.84f, 0.86f, 1f),
                WorldItemKind.SovietFlashlight => new Color(0.26f, 0.28f, 0.22f, 1f),
                WorldItemKind.DuctTape => new Color(0.56f, 0.58f, 0.60f, 1f),
                WorldItemKind.ThermiteFlare => new Color(1.0f, 0.54f, 0.16f, 1f),
                WorldItemKind.GramophoneRadio => new Color(0.38f, 0.24f, 0.16f, 1f),
                WorldItemKind.NagantRevolver => new Color(0.22f, 0.20f, 0.18f, 1f),
                WorldItemKind.JunkCinderblock => new Color(0.42f, 0.43f, 0.41f, 1f),
                WorldItemKind.JunkToolbox => new Color(0.58f, 0.18f, 0.14f, 1f),
                WorldItemKind.JunkOilDrum => new Color(0.34f, 0.26f, 0.18f, 1f),
                WorldItemKind.JunkWheelChock => new Color(0.76f, 0.56f, 0.12f, 1f),
                WorldItemKind.JunkAmmoCrate => new Color(0.26f, 0.30f, 0.20f, 1f),
                WorldItemKind.JunkWoodPallet => new Color(0.42f, 0.30f, 0.18f, 1f),
                WorldItemKind.JunkExtinguisherShell => new Color(0.52f, 0.20f, 0.18f, 1f),
                _ => Color.gray
            };

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Vector3 colliderSize = Vector3.Max(scale * 1.15f, new Vector3(0.20f, 0.20f, 0.20f));
            if (kind == WorldItemKind.NagantRevolver)
            {
                BuildNagantM1895Model(root.transform, sh, out _, out _, out _, out _, out _, out _, out _, 1.0f);
                colliderSize = new Vector3(0.14f, 0.22f, 0.34f);
            }
            else
            {
                GameObject vis = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(vis.GetComponent<Collider>());
                vis.name = "Mesh";
                vis.transform.SetParent(root.transform, false);
                vis.transform.localScale = scale;
                Material m = new Material(sh);
                m.SetColor("_BaseColor", mainCol);
                m.SetFloat("_Smoothness", kind == WorldItemKind.IsotopeVial ? 0.85f : 0.32f);
                if (kind == WorldItemKind.SignalFlare || kind == WorldItemKind.IsotopeVial || kind == WorldItemKind.CoolantPatch)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", mainCol * 0.55f);
                }

                vis.GetComponent<Renderer>().sharedMaterial = m;
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = colliderSize;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = !startDynamic;
            rb.mass = kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.JunkOilDrum ? 6.0f
                : kind == WorldItemKind.JunkCinderblock || kind == WorldItemKind.JunkWoodPallet ? 4.5f
                : kind == WorldItemKind.Co2Extinguisher || kind == WorldItemKind.JunkAmmoCrate ? 3.2f
                : kind == WorldItemKind.RubberDoorWedge ? 2.2f : 1.0f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            WorldItemPickup pickup = root.AddComponent<WorldItemPickup>();
            pickup.Configure(kind, 500 + (int)kind);
            return pickup;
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
            Material bluedSteel = MakeMat(sh, "Nagant_BluedSteel", new Color(0.30f, 0.34f, 0.40f, 1f), 0.56f, 0.58f);
            Material barrelHighlight = MakeMat(sh, "Nagant_SteelHi", new Color(0.38f, 0.42f, 0.48f, 1f), 0.52f, 0.64f);
            Material darkFlute = MakeMat(sh, "Nagant_DarkFlute", new Color(0.09f, 0.10f, 0.12f, 1f), 0.50f, 0.34f);
            Material walnut = MakeMat(sh, "Nagant_Walnut", new Color(0.28f, 0.13f, 0.07f, 1f), 0.0f, 0.24f);
            Material brass = MakeMat(sh, "Nagant_Brass", new Color(0.96f, 0.78f, 0.24f, 1f), 0.68f, 0.68f);
            brass.EnableKeyword("_EMISSION");
            brass.SetColor("_EmissionColor", new Color(0.90f, 0.68f, 0.18f, 1f) * 0.18f);
            Material livePrimer = MakeMat(sh, "Nagant_LivePrimer", new Color(1.0f, 0.62f, 0.26f, 1f), 0.65f, 0.66f);
            Material boreBlack = MakeMat(sh, "Nagant_Bore", new Color(0.02f, 0.02f, 0.025f, 1f), 0.15f, 0.05f);
            Material ivoryPip = MakeMat(sh, "Nagant_FrontPip", new Color(1.0f, 0.88f, 0.56f, 1f), 0.0f, 0.35f);
            ivoryPip.EnableKeyword("_EMISSION");
            ivoryPip.SetColor("_EmissionColor", new Color(1.0f, 0.80f, 0.34f, 1f) * 0.95f);

            GameObject model = new GameObject("NagantM1895_Sculpted");
            model.transform.SetParent(parent, false);
            model.transform.localScale = Vector3.one * uniformScale;
            Transform root = model.transform;

            // 1. Blued-steel receiver frame, front ring bridge, recoil shield & top strap
            AddPart(PrimitiveType.Cube, "Frame_Lower", root, new Vector3(0f, -0.008f, 0.026f), new Vector3(0.024f, 0.022f, 0.094f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_FrontBridge", root, new Vector3(0f, 0.022f, 0.068f), new Vector3(0.026f, 0.058f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_RecoilShieldBase", root, new Vector3(0f, 0.021f, -0.015f), new Vector3(0.031f, 0.058f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Frame_RecoilDome", root, new Vector3(0f, 0.022f, -0.010f), new Vector3(0.045f, 0.007f, 0.045f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Frame_TopStrap", root, new Vector3(0f, 0.050f, 0.028f), new Vector3(0.020f, 0.0085f, 0.092f), Quaternion.identity, bluedSteel, disableShadows);

            // Side receiver brass/steel screw pins
            AddPart(PrimitiveType.Cylinder, "Pin_L1", root, new Vector3(-0.013f, -0.006f, 0.010f), new Vector3(0.0055f, 0.002f, 0.0055f), Quaternion.Euler(0f, 0f, 90f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_R1", root, new Vector3(0.013f, -0.006f, 0.010f), new Vector3(0.0055f, 0.002f, 0.0055f), Quaternion.Euler(0f, 0f, 90f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_L2", root, new Vector3(-0.013f, 0.004f, -0.012f), new Vector3(0.006f, 0.002f, 0.006f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);
            AddPart(PrimitiveType.Cylinder, "Pin_R2", root, new Vector3(0.013f, 0.004f, -0.012f), new Vector3(0.006f, 0.002f, 0.006f), Quaternion.Euler(0f, 0f, 90f), brass, disableShadows);

            // Crisp rear V-notch iron sight ears
            AddPart(PrimitiveType.Cube, "RearSight_L", root, new Vector3(-0.0058f, 0.0568f, -0.012f), new Vector3(0.0046f, 0.0072f, 0.012f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "RearSight_R", root, new Vector3(0.0058f, 0.0568f, -0.012f), new Vector3(0.0046f, 0.0072f, 0.012f), Quaternion.identity, bluedSteel, disableShadows);

            // 2. Curved swept trigger guard + pivoted trigger blade
            AddPart(PrimitiveType.Cube, "Guard_Front", root, new Vector3(0f, -0.030f, 0.044f), new Vector3(0.009f, 0.026f, 0.007f), Quaternion.Euler(28f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Guard_Bottom", root, new Vector3(0f, -0.041f, 0.021f), new Vector3(0.009f, 0.0065f, 0.042f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "Guard_Rear", root, new Vector3(0f, -0.029f, -0.002f), new Vector3(0.009f, 0.028f, 0.007f), Quaternion.Euler(-24f, 0f, 0f), bluedSteel, disableShadows);

            GameObject trigGo = new GameObject("TriggerPivot");
            trigGo.transform.SetParent(root, false);
            trigGo.transform.localPosition = new Vector3(0f, -0.015f, 0.022f);
            triggerPivot = trigGo.transform;
            AddPart(PrimitiveType.Cube, "TriggerBlade", triggerPivot, new Vector3(0f, -0.014f, -0.003f), new Vector3(0.0055f, 0.024f, 0.0085f), Quaternion.Euler(14f, 0f, 0f), darkFlute, disableShadows);

            // 3. Curved Soviet red-walnut grip + steel straps + lanyard ring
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

            // 4. Fluted 7-chamber gas-seal cylinder with exposed brass rims & live/spent primer discs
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
                // Index 0 sits at 12 o'clock (aligned with barrel bore)
                float chamberAng = Mathf.PI * 0.5f - (i / 7f) * Mathf.PI * 2f;
                float cx = Mathf.Cos(chamberAng) * 0.0145f;
                float cy = Mathf.Sin(chamberAng) * 0.0145f;

                GameObject rim = AddPart(PrimitiveType.Cylinder, $"BrassRim_{i}", cylinderPivot, new Vector3(cx, cy, -0.026f), new Vector3(0.0112f, 0.0022f, 0.0112f), Quaternion.Euler(90f, 0f, 0f), brass, disableShadows);
                brassRims[i] = rim.GetComponent<Renderer>();

                GameObject primer = AddPart(PrimitiveType.Cylinder, $"Primer_{i}", cylinderPivot, new Vector3(cx, cy, -0.0282f), new Vector3(0.0052f, 0.0012f, 0.0052f), Quaternion.Euler(90f, 0f, 0f), livePrimer, disableShadows);
                primerDiscs[i] = primer.GetComponent<Renderer>();

                // Flute groove midway between chambers
                float fluteAng = chamberAng - (Mathf.PI / 7f);
                float fx = Mathf.Cos(fluteAng) * 0.0235f;
                float fy = Mathf.Sin(fluteAng) * 0.0235f;
                AddPart(PrimitiveType.Cylinder, $"Flute_{i}", cylinderPivot, new Vector3(fx, fy, 0.002f), new Vector3(0.0085f, 0.0165f, 0.0085f), Quaternion.Euler(90f, 0f, 0f), darkFlute, disableShadows);
            }

            // 5. Authentic octagonal barrel + forcing cone + recessed bore + ejector rod + crescent front blade sight
            AddPart(PrimitiveType.Cylinder, "ForcingCone", root, new Vector3(0f, 0.0365f, 0.079f), new Vector3(0.0225f, 0.009f, 0.0225f), Quaternion.Euler(90f, 0f, 0f), barrelHighlight, disableShadows);
            AddPart(PrimitiveType.Cube, "OctBarrel_A", root, new Vector3(0f, 0.0365f, 0.146f), new Vector3(0.0175f, 0.0175f, 0.132f), Quaternion.identity, barrelHighlight, disableShadows);
            AddPart(PrimitiveType.Cube, "OctBarrel_B", root, new Vector3(0f, 0.0365f, 0.146f), new Vector3(0.0175f, 0.0175f, 0.132f), Quaternion.Euler(0f, 0f, 45f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "MuzzleBore", root, new Vector3(0f, 0.0365f, 0.2125f), new Vector3(0.0092f, 0.0014f, 0.0092f), Quaternion.Euler(90f, 0f, 0f), boreBlack, disableShadows);

            // Under-barrel ejector rod & housing collar
            AddPart(PrimitiveType.Cylinder, "EjectorHousing", root, new Vector3(0f, 0.0175f, 0.128f), new Vector3(0.0096f, 0.056f, 0.0096f), Quaternion.Euler(90f, 0f, 0f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cube, "BarrelBand", root, new Vector3(0f, 0.027f, 0.184f), new Vector3(0.016f, 0.026f, 0.010f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cylinder, "EjectorTipKnob", root, new Vector3(0f, 0.0175f, 0.194f), new Vector3(0.012f, 0.0045f, 0.012f), Quaternion.Euler(90f, 0f, 0f), bluedSteel, disableShadows);

            // Tall crescent front blade sight with subtle pale ivory aiming pip
            AddPart(PrimitiveType.Cube, "FrontSightBase", root, new Vector3(0f, 0.047f, 0.194f), new Vector3(0.0065f, 0.0055f, 0.018f), Quaternion.identity, bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "FrontSightBlade", root, new Vector3(0f, 0.0545f, 0.196f), new Vector3(0.0034f, 0.013f, 0.011f), Quaternion.Euler(12f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "FrontSightPip", root, new Vector3(0f, 0.0575f, 0.1905f), new Vector3(0.0038f, 0.0040f, 0.0032f), Quaternion.identity, ivoryPip, disableShadows);

            // 6. Sculpted spur hammer (compact enough to sit cleanly beneath the rear V-notch when resting!)
            GameObject hamGo = new GameObject("HammerPivot");
            hamGo.transform.SetParent(root, false);
            hamGo.transform.localPosition = new Vector3(0f, 0.024f, -0.021f);
            hammerPivot = hamGo.transform;
            AddPart(PrimitiveType.Cube, "HammerBody", hammerPivot, new Vector3(0f, 0.015f, -0.005f), new Vector3(0.0088f, 0.028f, 0.012f), Quaternion.Euler(-16f, 0f, 0f), bluedSteel, disableShadows);
            AddPart(PrimitiveType.Cube, "HammerSpur", hammerPivot, new Vector3(0f, 0.029f, -0.015f), new Vector3(0.0096f, 0.011f, 0.019f), Quaternion.Euler(-40f, 0f, 0f), darkFlute, disableShadows);
            AddPart(PrimitiveType.Cube, "HammerPin", hammerPivot, new Vector3(0f, 0.018f, 0.006f), new Vector3(0.0056f, 0.0065f, 0.011f), Quaternion.identity, darkFlute, disableShadows);

            // 7. Muzzle tip & gas-gap anchors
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
