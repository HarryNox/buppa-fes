using System;
using System.IO;
using System.Linq;
using BuppaFes.Combat;
using BuppaFes.Feedback;
using BuppaFes.Player;
using BuppaFes.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BuppaFes.Editor
{
    /// <summary>
    /// The M1 weapon layer of the generated scene: the five gun viewmodels (production FBX models),
    /// the arsenal, projectiles, weapon crates, weapon effects and sounds, and the weapon HUD.
    /// Called by <see cref="SceneBuilder.Build"/> after the player, systems and HUD exist; kept in
    /// its own file so the weapon work and the enemy work touch different code.
    /// </summary>
    public static class WeaponRigBuilder
    {
        const string ArtDir = AssetFactory.Root + "/Art/Weapons";
        const string LibraryAudio = AssetFactory.AudioDir + "/Library";

        /// <summary>Viewmodels are built at this scale and pulled in close to the camera: same on-screen
        /// size as a full-size gun further away, but short enough that the barrel never pokes into a
        /// robot standing at body-slam range.</summary>
        const float ViewScale = 0.55f;

        struct Spec
        {
            public WeaponKind Kind;
            public string Model;
            public Vector3 Offset;      // grip position relative to the Viewmodel node, at ViewScale
            public Vector3 Euler;
            public float Flash;         // muzzle flash size multiplier
            public Color FlashTint;
            public float FireRate;      // shots (laser: damage ticks) per second
        }

        static readonly Spec[] Specs =
        {
            new Spec { Kind = WeaponKind.MachineGun, Model = "Weapon_MachineGun", Offset = new Vector3(0f, 0f, 0f), Euler = new Vector3(0f, -2f, 0f), Flash = 1f, FlashTint = Color.white, FireRate = 12f },
            new Spec { Kind = WeaponKind.Shotgun, Model = "Weapon_Shotgun", Offset = new Vector3(0f, -0.005f, -0.01f), Euler = new Vector3(0f, -2f, 0f), Flash = 1.1f, FlashTint = Color.white, FireRate = 1.6f },
            new Spec { Kind = WeaponKind.Rocket, Model = "Weapon_Rocket", Offset = new Vector3(0.022f, -0.058f, -0.01f), Euler = new Vector3(0f, -2.5f, 0f), Flash = 1f, FlashTint = Color.white, FireRate = 1.4f },
            new Spec { Kind = WeaponKind.Laser, Model = "Weapon_Laser", Offset = new Vector3(0f, -0.005f, 0.01f), Euler = new Vector3(0f, -2f, 0f), Flash = 0.8f, FlashTint = new Color(1f, 0.45f, 0.85f), FireRate = 20f },
            new Spec { Kind = WeaponKind.Hanabi, Model = "Weapon_Hanabi", Offset = new Vector3(0.015f, -0.045f, -0.005f), Euler = new Vector3(0f, -2.5f, 0f), Flash = 0.9f, FlashTint = new Color(1f, 0.85f, 0.5f), FireRate = 2.2f },
        };

        sealed class Assets
        {
            public Material Palette, Ring, Sparkle, LaserBeam, CrateBeam, ShellGlow;
            public Material CrateRed, CrateWhite, CrateGold, CrateGlow;
            public Material[] FlashTints;
        }

        public static void Build(AssetFactory.Palette p)
        {
            Assets a = BuildAssets(p);

            FpsController controller = Object.FindAnyObjectByType<FpsController>();
            ViewmodelMotion motion = Object.FindAnyObjectByType<ViewmodelMotion>();
            Hud hud = Object.FindAnyObjectByType<Hud>();
            if (controller == null || motion == null || hud == null)
                throw new InvalidOperationException("WeaponRigBuilder needs the player, viewmodel and HUD built first");
            Transform cam = motion.transform.parent;
            Transform vm = motion.transform;
            // The node ViewmodelMotion moves: grip of every gun sits here.
            vm.localPosition = new Vector3(0.125f, -0.15f, 0.21f);
            // ViewmodelMotion was tuned for the M0 gun (scale 0.8, 0.32 m out). Scale its
            // distances to the smaller, closer viewmodel so recoil and sway look the same.
            const float motionScale = 0.6f;
            SetFloat(motion, "kickBack", 0.075f * motionScale);
            SetFloat(motion, "swayAmount", 0.0018f * motionScale);
            SetFloat(motion, "swayMax", 0.06f * motionScale);
            SetFloat(motion, "bobAmount", 0.018f * motionScale);
            SetFloat(motion, "landDip", 0.06f * motionScale);

            // ---------------------------------------------------------------- systems
            var root = new GameObject("Weapons");
            WeaponFx fx = root.AddComponent<WeaponFx>();
            Set(fx, "additive", p.FxAdditive);
            Set(fx, "alphaBlended", p.FxAlpha);
            Set(fx, "ring", a.Ring);
            Set(fx, "glitter", a.Sparkle);
            Set(fx, "litOpaque", p.FxLit);
            Set(fx, "shellMesh", Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"));
            Set(fx, "flatQuad", p.FlashQuad);

            WeaponAudio audio = root.AddComponent<WeaponAudio>();
            audio.ShotgunShot.Clips = Clips("sfx_weapon_shotgun_01", "sfx_weapon_shotgun_02", "sfx_weapon_shotgun_03");
            audio.ShotgunPump.Clips = Clips("sfx_weapon_shotgun_pump_01");
            audio.RocketLaunch.Clips = Clips("sfx_weapon_rocket_01", "sfx_weapon_rocket_02");
            audio.RocketBlast.Clips = Clips("sfx_explosion_large_01", "sfx_explosion_large_02", "sfx_explosion_medium_01", "sfx_explosion_medium_02");
            audio.LaserStart.Clips = Clips("sfx_weapon_laser_01", "sfx_weapon_laser_02", "sfx_weapon_laser_03");
            audio.HanabiLaunch.Clips = Clips("sfx_weapon_hanabi_01", "sfx_weapon_hanabi_02");
            audio.HanabiBurst.Clips = Clips("sfx_weapon_hanabi_burst_01", "sfx_weapon_hanabi_burst_02", "sfx_weapon_hanabi_burst_03");
            audio.StarPop.Clips = Clips("sfx_explosion_small_01", "sfx_explosion_small_02", "sfx_explosion_small_03");
            audio.Pickup.Clips = Clips("sfx_weapon_pickup_01");
            audio.Expire.Clips = Clips("sfx_weapon_expire_01");
            audio.ExpireWarn.Clips = Clips("sfx_weapon_expire_warn_01");
            EditorUtility.SetDirty(audio);

            ProjectileSystem projectiles = root.AddComponent<ProjectileSystem>();
            Set(projectiles, "fx", fx);
            Set(projectiles, "audioSet", audio);

            // ---------------------------------------------------------------- viewmodels
            var weapons = new Weapon[WeaponKinds.Count];
            Transform rocketPart = null;
            foreach (Spec spec in Specs)
            {
                Transform model = InstantiateModel(spec.Model, vm, a.Palette);
                model.localPosition = spec.Offset;
                model.localRotation = Quaternion.Euler(spec.Euler);
                model.localScale = Vector3.one * ViewScale;

                Transform muzzleT = FindDeep(model, "Muzzle");
                Transform eject = FindDeep(model, "Eject");
                MuzzleFlash flash = BuildFlash(p, a, muzzleT, spec);

                Weapon w = spec.Kind switch
                {
                    WeaponKind.MachineGun => model.gameObject.AddComponent<MachineGun>(),
                    WeaponKind.Shotgun => model.gameObject.AddComponent<Shotgun>(),
                    WeaponKind.Rocket => model.gameObject.AddComponent<RocketLauncher>(),
                    WeaponKind.Laser => model.gameObject.AddComponent<LaserGun>(),
                    _ => model.gameObject.AddComponent<HanabiCannon>(),
                };
                Set(w, "aimOrigin", cam);
                Set(w, "muzzle", muzzleT);
                Set(w, "ejectionPort", eject);
                Set(w, "muzzleFlash", flash);
                Set(w, "viewmodel", motion);
                SetFloat(w, "fireRate", spec.FireRate);

                switch (w)
                {
                    case MachineGun mg:
                        Set(mg, "barrels", FindDeep(model, "Barrels"));
                        break;
                    case Shotgun sg:
                        Set(sg, "pump", FindDeep(model, "Pump"));
                        Set(sg, "fx", fx);
                        Set(sg, "audioSet", audio);
                        break;
                    case RocketLauncher rl:
                        rocketPart = FindDeep(model, "Rocket");
                        Set(rl, "loadedRocket", rocketPart);
                        Set(rl, "projectiles", projectiles);
                        Set(rl, "fx", fx);
                        Set(rl, "audioSet", audio);
                        break;
                    case LaserGun lg:
                        BuildLaserBeam(a, lg, muzzleT);
                        Set(lg, "coils", FindDeep(model, "Coils"));
                        Set(lg, "fx", fx);
                        Set(lg, "audioSet", audio);
                        break;
                    case HanabiCannon hc:
                        Set(hc, "shellDrum", FindDeep(model, "ShellDrum"));
                        Set(hc, "projectiles", projectiles);
                        Set(hc, "fx", fx);
                        Set(hc, "audioSet", audio);
                        break;
                }
                weapons[(int)spec.Kind] = w;
            }

            Set(controller, "weapon", weapons[(int)WeaponKind.MachineGun]);

            // ---------------------------------------------------------------- projectile views
            Mesh rocketMesh = rocketPart != null ? rocketPart.GetComponent<MeshFilter>().sharedMesh : null;
            Transform rocketsRoot = new GameObject("RocketViews").transform;
            rocketsRoot.SetParent(root.transform, false);
            var rockets = new Object[20];
            for (int i = 0; i < rockets.Length; i++)
            {
                Transform t = MeshView($"Rocket{i:00}", rocketsRoot, rocketMesh, a.Palette, 1.6f);
                rockets[i] = t;
            }
            SetArray(projectiles, "rocketViews", rockets);

            Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            Transform shellsRoot = new GameObject("HanabiShellViews").transform;
            shellsRoot.SetParent(root.transform, false);
            var shells = new Object[24];
            for (int i = 0; i < shells.Length; i++)
                shells[i] = MeshView($"Shell{i:00}", shellsRoot, sphere, a.ShellGlow, 0.32f);
            SetArray(projectiles, "shellViews", shells);

            // ---------------------------------------------------------------- arsenal + crates
            WeaponArsenal arsenal = root.AddComponent<WeaponArsenal>();
            SetArray(arsenal, "weapons", weapons.Cast<Object>().ToArray());
            Set(arsenal, "controller", controller);
            Set(arsenal, "audioSet", audio);

            WeaponCrateSystem crates = root.AddComponent<WeaponCrateSystem>();
            Set(crates, "arsenal", arsenal);
            Set(crates, "fx", fx);
            Transform cratesRoot = new GameObject("CrateViews").transform;
            cratesRoot.SetParent(root.transform, false);
            var crateViews = new Object[3];
            for (int i = 0; i < crateViews.Length; i++) crateViews[i] = BuildCrate(a, cratesRoot, i);
            SetArray(crates, "crateViews", crateViews);

            BuildHud(p, hud, arsenal);
        }

        // ------------------------------------------------------------------ assets

        static Assets BuildAssets(AssetFactory.Palette p)
        {
            var a = new Assets();

            Texture2D baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/Textures/T_BuppaPalette.png");
            Texture2D emissionMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/Textures/T_BuppaPalette_Emission.png");
            if (baseMap == null || emissionMap == null) throw new InvalidOperationException($"Weapon palette textures missing in {ArtDir}/Textures");

            Material pal = LoadOrCreate("M_WeaponPalette", "Universal Render Pipeline/Lit");
            pal.SetTexture("_BaseMap", baseMap);
            pal.SetColor("_BaseColor", Color.white);
            pal.SetFloat("_Smoothness", 0.42f);
            pal.SetFloat("_Metallic", 0f);
            pal.SetTexture("_EmissionMap", emissionMap);
            pal.SetColor("_EmissionColor", Color.white * 3f);
            pal.EnableKeyword("_EMISSION");
            pal.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            a.Palette = Persist(pal);

            Texture2D ring = SaveTexture("T_Ring", 256, (u, v) =>
            {
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float band = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.07f, 2f));
                float inner = Mathf.Clamp01(1f - r) * 0.18f * Mathf.Clamp01(r / 0.86f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(band + inner));
            });
            Texture2D sparkle = SaveTexture("T_Sparkle", 128, (u, v) =>
            {
                Vector2 d = new Vector2(u - 0.5f, v - 0.5f) * 2f;
                float core = Mathf.Exp(-d.sqrMagnitude * 40f);
                float rays = Mathf.Exp(-Mathf.Abs(d.x) * 30f) * Mathf.Clamp01(1f - Mathf.Abs(d.y))
                             + Mathf.Exp(-Mathf.Abs(d.y) * 30f) * Mathf.Clamp01(1f - Mathf.Abs(d.x));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(core + rays * 0.85f));
            });
            // Beam: u runs along the line (LineRenderer stretch), v across it.
            Texture2D beam = SaveTexture("T_Beam", 64, (u, v) =>
            {
                float across = Mathf.Abs(v - 0.5f) * 2f;
                float a0 = Mathf.Pow(Mathf.Clamp01(1f - across), 1.8f);
                return new Color(1f, 1f, 1f, a0);
            });
            Texture2D crateBeam = SaveTexture("T_CrateBeam", 64, (u, v) =>
            {
                float across = Mathf.Abs(v - 0.5f) * 2f;
                float a0 = Mathf.Pow(Mathf.Clamp01(1f - across), 2.2f) * Mathf.Pow(1f - u, 1.6f) * Mathf.Clamp01(u * 12f);
                return new Color(1f, 1f, 1f, a0);
            });

            a.Ring = Particle("M_FxRing", ring, 2.2f);
            a.Sparkle = Particle("M_FxSparkle", sparkle, 3f);
            a.LaserBeam = Particle("M_LaserBeam", beam, 4f);
            a.CrateBeam = Particle("M_CrateBeam", crateBeam, 1.6f);
            a.ShellGlow = Glow("M_HanabiShell", new Color(1f, 0.85f, 0.5f), 5f);

            a.CrateRed = Lit("M_CrateRed", new Color(0.9f, 0.16f, 0.2f), 0.45f);
            a.CrateWhite = Lit("M_CrateWhite", new Color(0.97f, 0.94f, 0.88f), 0.35f);
            a.CrateGold = Lit("M_CrateGold", new Color(1f, 0.78f, 0.25f), 0.7f);
            a.CrateGlow = Glow("M_CrateGlow", new Color(1f, 0.82f, 0.4f), 3.5f);

            a.FlashTints = new Material[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                if (Specs[i].FlashTint == Color.white)
                {
                    a.FlashTints[i] = p.MuzzleFlash;
                    continue;
                }
                Material m = LoadOrCreate($"M_MuzzleFlash_{Specs[i].Kind}", "BuppaFes/ParticleAdditive");
                m.SetTexture("_BaseMap", p.Star);
                m.SetColor("_Color", Specs[i].FlashTint);
                m.SetFloat("_Intensity", 3.2f);
                a.FlashTints[i] = Persist(m);
            }
            return a;
        }

        // ------------------------------------------------------------------ parts

        static Transform InstantiateModel(string name, Transform parent, Material palette)
        {
            string path = $"{ArtDir}/{name}.fbx";
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) throw new InvalidOperationException($"Missing model {path}");
            GameObject go = Object.Instantiate(src, parent, false);
            go.name = "VM_" + name.Replace("Weapon_", ""); // not the bare name: the rocket model has a part called "Rocket"
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;
            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = palette;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            return go.transform;
        }

        static MuzzleFlash BuildFlash(AssetFactory.Palette p, Assets a, Transform muzzle, Spec spec)
        {
            // Sizes were authored for the M0 gun (scale 0.8): keep the same world size here.
            float s = 0.8f / ViewScale * spec.Flash;
            Material mat = a.FlashTints[Array.IndexOf(Specs, spec)];

            Transform flashRoot = Child(muzzle, "MuzzleFlash", Vector3.zero);
            flashRoot.localScale = Vector3.one * s;
            Renderer front = FlashSprite(p, mat, flashRoot, "Front", new Vector3(0f, 0f, 0.06f), Quaternion.identity, new Vector3(0.32f, 0.32f, 1f));
            Renderer side = FlashSprite(p, mat, flashRoot, "Side", new Vector3(0f, 0f, 0.14f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.42f, 0.16f, 1f));

            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(flashRoot, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.05f, 0.1f);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = spec.FlashTint == Color.white ? new Color(1f, 0.72f, 0.4f) : spec.FlashTint;
            l.range = 7f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;

            MuzzleFlash flash = flashRoot.gameObject.AddComponent<MuzzleFlash>();
            SetArray(flash, "sprites", new Object[] { front, side });
            Set(flash, "flashLight", l);
            return flash;
        }

        static Renderer FlashSprite(AssetFactory.Palette p, Material mat, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = p.FlashQuad;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static void BuildLaserBeam(Assets a, LaserGun laser, Transform muzzle)
        {
            LineRenderer Line(string name, int order)
            {
                var go = new GameObject(name);
                go.transform.SetParent(laser.transform, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.SetPositions(new[] { Vector3.zero, Vector3.forward });
                lr.sharedMaterial = a.LaserBeam;
                lr.textureMode = LineTextureMode.Stretch;
                lr.alignment = LineAlignment.View;
                lr.numCapVertices = 0;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.lightProbeUsage = LightProbeUsage.Off;
                lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                lr.sortingOrder = order;
                lr.enabled = false;
                return lr;
            }

            LineRenderer glow = Line("BeamGlow", 0);
            LineRenderer core = Line("BeamCore", 1);

            var lightGo = new GameObject("BeamLight");
            lightGo.transform.SetParent(muzzle, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.2f);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.4f, 0.85f);
            l.range = 6f;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;

            AudioSource loop = laser.gameObject.AddComponent<AudioSource>();
            loop.clip = Clips("sfx_weapon_laser_beam_loop_01")[0];
            loop.loop = true;
            loop.playOnAwake = false;
            loop.spatialBlend = 0f;
            loop.volume = 0f;

            Set(laser, "glow", glow);
            Set(laser, "core", core);
            Set(laser, "beamLight", l);
            Set(laser, "loop", loop);
        }

        static Transform MeshView(string name, Transform parent, Mesh mesh, Material mat, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>Festival gift box: red box, white lid, gold ribbon and bow, glowing seam, and a
        /// tall light beam so it can be spotted from across the plaza.</summary>
        static Transform BuildCrate(Assets a, Transform parent, int index)
        {
            var root = new GameObject($"Crate{index}").transform;
            root.SetParent(parent, false);

            void Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
            {
                GameObject go = GameObject.CreatePrimitive(type);
                go.name = name;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.Euler(euler);
                go.transform.localScale = scale;
                MeshRenderer r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            Part(PrimitiveType.Cube, "Box", new Vector3(0f, -0.05f, 0f), new Vector3(0.62f, 0.5f, 0.62f), a.CrateRed);
            Part(PrimitiveType.Cube, "Lid", new Vector3(0f, 0.24f, 0f), new Vector3(0.7f, 0.14f, 0.7f), a.CrateWhite);
            Part(PrimitiveType.Cube, "Seam", new Vector3(0f, 0.16f, 0f), new Vector3(0.64f, 0.03f, 0.64f), a.CrateGlow);
            Part(PrimitiveType.Cube, "RibbonX", new Vector3(0f, 0.02f, 0f), new Vector3(0.72f, 0.62f, 0.12f), a.CrateGold);
            Part(PrimitiveType.Cube, "RibbonZ", new Vector3(0f, 0.02f, 0f), new Vector3(0.12f, 0.62f, 0.72f), a.CrateGold);
            Part(PrimitiveType.Cube, "BowL", new Vector3(-0.1f, 0.38f, 0f), new Vector3(0.2f, 0.14f, 0.08f), a.CrateGold, new Vector3(0f, 0f, 30f));
            Part(PrimitiveType.Cube, "BowR", new Vector3(0.1f, 0.38f, 0f), new Vector3(0.2f, 0.14f, 0.08f), a.CrateGold, new Vector3(0f, 0f, -30f));
            Part(PrimitiveType.Sphere, "Knot", new Vector3(0f, 0.36f, 0f), new Vector3(0.1f, 0.1f, 0.1f), a.CrateGlow);

            var beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(root, false);
            LineRenderer beam = beamGo.AddComponent<LineRenderer>();
            beam.useWorldSpace = false;
            beam.positionCount = 2;
            beam.SetPositions(new[] { new Vector3(0f, -0.5f, 0f), new Vector3(0f, 7f, 0f) });
            beam.sharedMaterial = a.CrateBeam;
            beam.textureMode = LineTextureMode.Stretch;
            beam.alignment = LineAlignment.View;
            beam.widthMultiplier = 0.9f;
            beam.startColor = beam.endColor = new Color(1f, 0.8f, 0.35f, 1f);
            beam.shadowCastingMode = ShadowCastingMode.Off;
            beam.receiveShadows = false;
            beam.lightProbeUsage = LightProbeUsage.Off;
            beam.reflectionProbeUsage = ReflectionProbeUsage.Off;

            root.gameObject.SetActive(false);
            return root;
        }

        // ------------------------------------------------------------------ HUD

        static void BuildHud(AssetFactory.Palette p, Hud hud, WeaponArsenal arsenal)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            RectTransform canvas = (RectTransform)hud.transform;
            WeaponHud wh = hud.gameObject.AddComponent<WeaponHud>();

            // Weapon panel (bottom right): name over a remaining-time bar, seconds at the end.
            RectTransform panel = Rect(canvas, "WeaponPanel", new Vector2(1f, 0f), new Vector2(-60f, 56f), new Vector2(440f, 90f), new Vector2(1f, 0f));
            Text name = Txt(panel, "Name", font, "MACHINE GUN", 40, TextAnchor.LowerRight, Color.white);
            name.rectTransform.anchorMin = name.rectTransform.anchorMax = new Vector2(1f, 1f);
            name.rectTransform.pivot = new Vector2(1f, 1f);
            name.rectTransform.anchoredPosition = new Vector2(0f, 0f);
            name.rectTransform.sizeDelta = new Vector2(440f, 50f);

            Image back = Img(panel, "TimerBack", p.WhiteSprite, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            back.rectTransform.anchorMin = back.rectTransform.anchorMax = new Vector2(1f, 0f);
            back.rectTransform.pivot = new Vector2(1f, 0f);
            back.rectTransform.anchoredPosition = new Vector2(-70f, 4f);
            back.rectTransform.sizeDelta = new Vector2(330f, 22f);
            Image fill = Img(back.rectTransform, "Fill", p.WhiteSprite, Color.white);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = new Vector2(3f, 3f);
            fill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;

            Text secs = Txt(panel, "Seconds", font, "", 40, TextAnchor.MiddleRight, Color.white);
            secs.rectTransform.anchorMin = secs.rectTransform.anchorMax = new Vector2(1f, 0f);
            secs.rectTransform.pivot = new Vector2(1f, 0f);
            secs.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            secs.rectTransform.sizeDelta = new Vector2(64f, 44f);

            // Pickup / time-up banner (under the crosshair, clear of the wave banner above it).
            RectTransform bannerRoot = Rect(canvas, "WeaponBanner", new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(1000f, 120f));
            CanvasGroup bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            Text banner = Txt(bannerRoot, "Text", font, "", 86, TextAnchor.MiddleCenter, Color.white);
            Stretch(banner.rectTransform);
            Outline(banner.gameObject, 4f, new Color(0.3f, 0.05f, 0.2f, 1f));

            // 3-2-1 countdown, just below the crosshair.
            RectTransform cdRoot = Rect(canvas, "WeaponCountdown", new Vector2(0.5f, 0.5f), new Vector2(0f, -80f), new Vector2(200f, 110f));
            CanvasGroup cdGroup = cdRoot.gameObject.AddComponent<CanvasGroup>();
            Text cd = Txt(cdRoot, "Text", font, "3", 104, TextAnchor.MiddleCenter, new Color(1f, 0.93f, 0.55f));
            Stretch(cd.rectTransform);
            Outline(cd.gameObject, 5f, new Color(0.75f, 0.05f, 0.12f, 1f));

            Set(wh, "arsenal", arsenal);
            Set(wh, "panel", panel);
            Set(wh, "nameText", name);
            Set(wh, "secondsText", secs);
            Set(wh, "timerBack", back);
            Set(wh, "timerFill", fill);
            Set(wh, "bannerGroup", bannerGroup);
            Set(wh, "bannerText", banner);
            Set(wh, "countdownGroup", cdGroup);
            Set(wh, "countdownText", cd);
        }

        // ------------------------------------------------------------------ helpers

        static AudioClip[] Clips(params string[] names)
        {
            return names.Select(n =>
            {
                string path = $"{LibraryAudio}/{n}.wav";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new InvalidOperationException($"Missing audio clip {path}");
                return clip;
            }).ToArray();
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            throw new InvalidOperationException($"{root.name} has no child named {name}");
        }

        static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        static Texture2D SaveTexture(string name, int size, Func<float, float, Color> pixel)
        {
            string path = $"{AssetFactory.TexturesDir}/{name}.png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = pixel((x + 0.5f) / size, (y + 0.5f) / size);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Particle(string name, Texture2D tex, float intensity)
        {
            Material m = LoadOrCreate(name, "BuppaFes/ParticleAdditive");
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Intensity", intensity);
            return Persist(m);
        }

        static Material Glow(string name, Color color, float intensity)
        {
            Material m = LoadOrCreate(name, "BuppaFes/UnlitGlow");
            m.SetColor("_Color", color);
            m.SetFloat("_Intensity", intensity);
            return Persist(m);
        }

        static Material Lit(string name, Color color, float smoothness)
        {
            Material m = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            return Persist(m);
        }

        static Material LoadOrCreate(string name, string shaderName)
        {
            string path = $"{AssetFactory.MaterialsDir}/{name}.mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader not found: {shaderName}");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) return new Material(shader) { name = name };
            if (m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>Create the asset only once every property is set (see AssetFactory.Persist).</summary>
        static Material Persist(Material m)
        {
            if (!AssetDatabase.Contains(m))
            {
                AssetDatabase.CreateAsset(m, $"{AssetFactory.MaterialsDir}/{m.name}.mat");
                return m;
            }
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image Img(Transform parent, string name, Sprite sprite, Color color)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text Txt(Transform parent, string name, Font font, string text, int size, TextAnchor align, Color color)
        {
            RectTransform rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 60f));
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            Outline(rt.gameObject, 2f, null);
            return t;
        }

        static void Outline(GameObject go, float distance, Color? color)
        {
            UnityEngine.UI.Outline o = go.GetComponent<UnityEngine.UI.Outline>();
            if (o == null) o = go.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = color ?? new Color(0.05f, 0.02f, 0.1f, 0.85f);
            o.effectDistance = new Vector2(distance, -distance);
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} not found");
            prop.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) throw new InvalidOperationException($"{target.GetType().Name}.{field} is not an array");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
