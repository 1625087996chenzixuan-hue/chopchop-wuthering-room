#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace WutheringPrototype.EditorTools
{
    /// <summary>
    /// Generates the whitebox room scene, the furniture prefabs and the room database.
    /// Everything is idempotent: re-running rebuilds assets from scratch.
    /// </summary>
    public static class RoomSceneBuilder
    {
        private const string RootDir = "Assets/WutheringPrototype";
        private const string MatDir = RootDir + "/Materials";
        private const string PrefabDir = RootDir + "/Prefabs";
        private const string SceneDir = RootDir + "/Scenes";
        private const string DataDir = RootDir + "/Data";
        private const string ScenePath = SceneDir + "/Room_Exploration_Test.unity";
        private const string DatabasePath = DataDir + "/RoomDatabase.asset";

        private static readonly Vector3 RoomCenter = new Vector3(0f, 0f, 0f);
        private static readonly Vector3 RoomSize = new Vector3(8f, 3f, 6f);

        [MenuItem("Wuthering/Rebuild Room Prototype Scene", false, 1)]
        public static void BuildFromMenu()
        {
            Build();
            EditorUtility.DisplayDialog("Wuthering Prototype",
                "房间场景已重新生成：\n" + ScenePath, "OK");
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                Build();
                Debug.Log("[Builder] DONE " + ScenePath);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Builder] FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Batch check: the original Chop Chop scenes must still open cleanly.</summary>
        public static void VerifyOriginalScene()
        {
            try
            {
                const string original = "Assets/Scenes/Initialization.unity";
                Scene s = EditorSceneManager.OpenScene(original, OpenSceneMode.Single);
                Debug.Log($"[Verify] opened '{s.path}' name={s.name} rootCount={s.rootCount}");

                const string second = "Assets/Scenes/Locations/Beach.unity";
                Scene b = EditorSceneManager.OpenScene(second, OpenSceneMode.Single);
                Debug.Log($"[Verify] opened '{b.path}' name={b.name} rootCount={b.rootCount}");

                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Debug.Log("[Verify] OK original scenes load, prototype scene reloaded");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Verify] FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            EnsureFolder(RootDir);
            EnsureFolder(MatDir);
            EnsureFolder(PrefabDir);
            EnsureFolder(SceneDir);
            EnsureFolder(DataDir);

            var mats = CreateMaterials();
            PrototypeRoomDatabase db = CreateDatabase();

            Dictionary<string, GameObject> prefabs = BuildPrefabs(mats);
            Scene scene = BuildScene(prefabs, mats, db);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Builder] scene saved: " + ScenePath);
        }

        // ------------------------------------------------------------------ materials

        private class MatSet
        {
            public Material floor, wall, wood, woodDark, fabric, metal, glass, rug;
            public Material player, npc, lamp, accent, paper;
        }

        private static MatSet CreateMaterials()
        {
            var set = new MatSet
            {
                floor = Mat("M_Floor", new Color(0.42f, 0.31f, 0.22f), 0.15f),
                wall = Mat("M_Wall", new Color(0.80f, 0.77f, 0.70f), 0.05f, true),
                wood = Mat("M_Wood", new Color(0.38f, 0.26f, 0.17f), 0.25f),
                woodDark = Mat("M_WoodDark", new Color(0.24f, 0.17f, 0.12f), 0.2f),
                fabric = Mat("M_Fabric", new Color(0.52f, 0.45f, 0.52f), 0.05f),
                metal = Mat("M_Metal", new Color(0.55f, 0.57f, 0.60f), 0.75f),
                glass = Mat("M_Glass", new Color(0.16f, 0.24f, 0.34f), 0.9f),
                rug = Mat("M_Rug", new Color(0.45f, 0.20f, 0.21f), 0.02f),
                player = Mat("M_Player", new Color(0.28f, 0.55f, 0.80f), 0.4f),
                npc = Mat("M_Npc", new Color(0.55f, 0.50f, 0.44f), 0.2f),
                lamp = Mat("M_Lamp", new Color(1f, 0.86f, 0.62f), 0.3f, false, new Color(1f, 0.78f, 0.45f) * 2.2f),
                accent = Mat("M_Accent", new Color(0.70f, 0.58f, 0.30f), 0.35f),
                paper = Mat("M_Paper", new Color(0.90f, 0.87f, 0.78f), 0.1f)
            };
            return set;
        }

        private static Material Mat(string name, Color color, float smoothness, bool transparent = false, Color? emission = null)
        {
            string path = MatDir + "/" + name + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.shader != shader) mat.shader = shader;

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetColor("_Color", color);

            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.EnableKeyword("_SURFACE_TYPE_OPAQUE");
                mat.renderQueue = (int)RenderQueue.Geometry;
                mat.SetOverrideTag("RenderType", "Opaque");
            }

            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ prefabs

        private static Dictionary<string, GameObject> BuildPrefabs(MatSet m)
        {
            var dict = new Dictionary<string, GameObject>();

            dict["Bed"] = SavePrefab(BuildBed(m));
            dict["Desk"] = SavePrefab(BuildDesk(m));
            dict["Chair"] = SavePrefab(BuildChair(m));
            dict["Wardrobe"] = SavePrefab(BuildWardrobe(m));
            dict["LowCabinet"] = SavePrefab(BuildLowCabinet(m));
            dict["Rug"] = SavePrefab(BuildRug(m));
            dict["Nightstand"] = SavePrefab(BuildNightstand(m));
            dict["Window"] = SavePrefab(BuildWindow(m));
            dict["Notebook"] = SavePrefab(BuildNotebook(m));
            dict["DeskLamp"] = SavePrefab(BuildDeskLamp(m));
            dict["Books"] = SavePrefab(BuildBooks(m));
            dict["Plant"] = SavePrefab(BuildPlant(m));
            dict["Npc"] = SavePrefab(BuildNpc(m));

            return dict;
        }

        private static GameObject SavePrefab(GameObject go)
        {
            string path = PrefabDir + "/" + go.name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject InteractableRoot(string name, string entryId, InteractionKind kind,
            Vector3 colliderSize, Vector3 colliderCenter, out GameObject visual)
        {
            var root = new GameObject(name);
            var interactable = root.AddComponent<Interactable>();
            interactable.entryId = entryId;
            interactable.kind = kind;

            visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);

            var box = root.AddComponent<BoxCollider>();
            box.size = colliderSize;
            box.center = colliderCenter;

            var focus = new GameObject("InteractionPoint");
            focus.transform.SetParent(root.transform, false);
            focus.transform.localPosition = colliderCenter;
            interactable.focusPoint = focus.transform;

            return root;
        }

        private static void FinalizeInteractable(GameObject root)
        {
            var interactable = root.GetComponent<Interactable>();
            interactable.highlightRenderers = root.GetComponentsInChildren<Renderer>(true);
        }

        private static GameObject Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (euler != default) go.transform.localEulerAngles = euler;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        private static GameObject Cyl(GameObject parent, Vector3 pos, float radius, float height, Material mat, Vector3 euler = default)
        {
            return Part(parent, PrimitiveType.Cylinder, pos + Vector3.up * (height * 0.5f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), mat, euler);
        }

        private static GameObject BuildBed(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Bed", "bed_main", InteractionKind.Inspect,
                new Vector3(1.75f, 0.8f, 2.35f), new Vector3(0f, 0.4f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), new Vector3(1.75f, 0.4f, 2.35f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(1.62f, 0.2f, 2.2f), m.fabric);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.62f, -0.25f), new Vector3(1.64f, 0.08f, 1.5f), m.accent);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.64f, 0.85f), new Vector3(0.8f, 0.14f, 0.42f), m.paper);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.85f, 1.18f), new Vector3(1.75f, 0.9f, 0.09f), m.wood);
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildDesk(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Desk", "desk_main", InteractionKind.Inspect,
                new Vector3(1.95f, 0.82f, 0.85f), new Vector3(0f, 0.41f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.76f, 0f), new Vector3(1.95f, 0.09f, 0.85f), m.wood);
            float[] xs = { -0.88f, 0.88f };
            float[] zs = { -0.34f, 0.34f };
            foreach (float x in xs)
            {
                foreach (float z in zs)
                {
                    Part(v, PrimitiveType.Cube, new Vector3(x, 0.36f, z), new Vector3(0.08f, 0.72f, 0.08f), m.woodDark);
                }
            }
            Part(v, PrimitiveType.Cube, new Vector3(0.55f, 0.52f, 0f), new Vector3(0.55f, 0.38f, 0.72f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0.55f, 0.52f, 0.37f), new Vector3(0.42f, 0.06f, 0.03f), m.metal);
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildChair(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Chair", "desk_chair", InteractionKind.Inspect,
                new Vector3(0.58f, 0.95f, 0.58f), new Vector3(0f, 0.47f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.56f, 0.07f, 0.56f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.72f, -0.24f), new Vector3(0.56f, 0.55f, 0.07f), m.wood);
            float[] xs = { -0.22f, 0.22f };
            float[] zs = { -0.22f, 0.22f };
            foreach (float x in xs)
            {
                foreach (float z in zs)
                {
                    Part(v, PrimitiveType.Cube, new Vector3(x, 0.22f, z), new Vector3(0.06f, 0.44f, 0.06f), m.woodDark);
                }
            }
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildWardrobe(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Wardrobe", "wardrobe_main", InteractionKind.Inspect,
                new Vector3(1.7f, 2.25f, 0.68f), new Vector3(0f, 1.12f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 1.1f, 0f), new Vector3(1.7f, 2.2f, 0.62f), m.wood);
            Part(v, PrimitiveType.Cube, new Vector3(-0.42f, 1.1f, 0.32f), new Vector3(0.8f, 2.05f, 0.05f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0.42f, 1.1f, 0.32f), new Vector3(0.8f, 2.05f, 0.05f), m.woodDark);
            Part(v, PrimitiveType.Cylinder, new Vector3(-0.06f, 1.05f, 0.36f), new Vector3(0.04f, 0.08f, 0.04f), m.metal, new Vector3(90f, 0f, 0f));
            Part(v, PrimitiveType.Cylinder, new Vector3(0.06f, 1.05f, 0.36f), new Vector3(0.04f, 0.08f, 0.04f), m.metal, new Vector3(90f, 0f, 0f));
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildLowCabinet(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("LowCabinet", "low_cabinet", InteractionKind.Inspect,
                new Vector3(1.35f, 0.78f, 0.5f), new Vector3(0f, 0.39f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.36f, 0f), new Vector3(1.3f, 0.72f, 0.46f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.73f, 0f), new Vector3(1.36f, 0.06f, 0.52f), m.wood);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.4f, 0.24f), new Vector3(1.1f, 0.03f, 0.02f), m.metal);
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildRug(MatSet m)
        {
            var root = new GameObject("Rug");
            var visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.011f, 0f), new Vector3(2.9f, 0.02f, 2.1f), m.rug);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.013f, 0f), new Vector3(2.5f, 0.02f, 1.75f), m.accent);
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(2.9f, 0.03f, 2.1f);
            box.center = new Vector3(0f, 0.015f, 0f);
            return root;
        }

        private static GameObject BuildNightstand(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Nightstand", "nightstand", InteractionKind.Inspect,
                new Vector3(0.52f, 0.58f, 0.46f), new Vector3(0f, 0.29f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.28f, 0f), new Vector3(0.5f, 0.52f, 0.44f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(0.55f, 0.05f, 0.49f), m.wood);
            Part(v, PrimitiveType.Cylinder, new Vector3(0f, 0.72f, 0f), new Vector3(0.16f, 0.06f, 0.16f), m.lamp);
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildWindow(MatSet m)
        {
            var root = new GameObject("Window");
            var visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);

            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(1.5f, 1.45f, 0.06f), m.woodDark);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0f, 0.035f), new Vector3(1.3f, 1.25f, 0.03f), m.glass);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0f, 0.06f), new Vector3(0.05f, 1.25f, 0.02f), m.wood);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0f, 0.06f), new Vector3(1.3f, 0.05f, 0.02f), m.wood);
            Part(visual, PrimitiveType.Cube, new Vector3(0f, -0.76f, 0.1f), new Vector3(1.6f, 0.08f, 0.18f), m.wood);

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(1.5f, 1.45f, 0.12f);
            return root;
        }

        private static GameObject BuildNotebook(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Notebook", "desk_note", InteractionKind.Pickup,
                new Vector3(0.36f, 0.09f, 0.28f), new Vector3(0f, 0.045f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.34f, 0.05f, 0.26f), m.woodDark);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(0.3f, 0.02f, 0.22f), m.paper);
            Part(v, PrimitiveType.Cube, new Vector3(0.02f, 0.071f, 0f), new Vector3(0.26f, 0.005f, 0.005f), m.metal);
            FinalizeInteractable(root);
            return root;
        }

        private static GameObject BuildDeskLamp(MatSet m)
        {
            var root = new GameObject("DeskLamp");
            var visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);

            Part(visual, PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.24f, 0.02f, 0.24f), m.metal);
            Part(visual, PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), new Vector3(0.05f, 0.4f, 0.05f), m.metal);
            Part(visual, PrimitiveType.Sphere, new Vector3(0f, 0.46f, 0f), new Vector3(0.26f, 0.24f, 0.26f), m.lamp);

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.3f, 0.6f, 0.3f);
            box.center = new Vector3(0f, 0.3f, 0f);

            var lightGo = new GameObject("LampLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.55f);
            light.intensity = 1.6f;
            light.range = 4.5f;
            light.shadows = LightShadows.None;

            return root;
        }

        private static GameObject BuildBooks(MatSet m)
        {
            var root = new GameObject("Books");
            var visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);

            Part(visual, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.3f, 0.06f, 0.22f), m.accent);
            Part(visual, PrimitiveType.Cube, new Vector3(0.01f, 0.085f, 0.01f), new Vector3(0.28f, 0.05f, 0.2f), m.rug);
            Part(visual, PrimitiveType.Cube, new Vector3(0.02f, 0.13f, 0f), new Vector3(0.26f, 0.04f, 0.19f), m.wood);

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.32f, 0.16f, 0.24f);
            box.center = new Vector3(0f, 0.08f, 0f);
            return root;
        }

        private static GameObject BuildPlant(MatSet m)
        {
            var root = new GameObject("Plant");
            var visual = new GameObject("VisualModel");
            visual.transform.SetParent(root.transform, false);

            Part(visual, PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f), new Vector3(0.44f, 0.36f, 0.44f), m.rug);
            Part(visual, PrimitiveType.Sphere, new Vector3(0f, 0.78f, 0f), new Vector3(0.62f, 0.7f, 0.62f), m.woodDark);
            Part(visual, PrimitiveType.Sphere, new Vector3(0.18f, 1.05f, 0.1f), new Vector3(0.34f, 0.4f, 0.34f), m.woodDark);

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(0.6f, 1.35f, 0.6f);
            box.center = new Vector3(0f, 0.67f, 0f);
            return root;
        }

        private static GameObject BuildNpc(MatSet m)
        {
            GameObject visual;
            GameObject root = InteractableRoot("Npc_Housekeeper", "npc_housekeeper", InteractionKind.Npc,
                new Vector3(0.75f, 1.75f, 0.75f), new Vector3(0f, 0.87f, 0f), out visual);
            var v = visual;

            Part(v, PrimitiveType.Capsule, new Vector3(0f, 0.75f, 0f), new Vector3(0.55f, 0.75f, 0.55f), m.npc);
            Part(v, PrimitiveType.Sphere, new Vector3(0f, 1.55f, 0f), new Vector3(0.42f, 0.44f, 0.42f), m.paper);
            Part(v, PrimitiveType.Cube, new Vector3(0f, 1.72f, 0f), new Vector3(0.5f, 0.12f, 0.5f), m.woodDark); // hair / cap
            Part(v, PrimitiveType.Cylinder, new Vector3(-0.34f, 0.85f, 0f), new Vector3(0.14f, 0.6f, 0.14f), m.npc, new Vector3(0f, 0f, 8f));
            Part(v, PrimitiveType.Cylinder, new Vector3(0.34f, 0.85f, 0f), new Vector3(0.14f, 0.6f, 0.14f), m.npc, new Vector3(0f, 0f, -8f));

            FinalizeInteractable(root);
            return root;
        }

        // ------------------------------------------------------------------ database

        private static PrototypeRoomDatabase CreateDatabase()
        {
            PrototypeRoomDatabase db = AssetDatabase.LoadAssetAtPath<PrototypeRoomDatabase>(DatabasePath);
            bool isNew = db == null;
            if (isNew) db = ScriptableObject.CreateInstance<PrototypeRoomDatabase>();

            db.sceneId = "room_wuthering_bedroom_01";
            db.openingObjective = "调查这间房间。";
            db.controlHints = new List<string>
            {
                "WASD 移动角色",
                "按住鼠标右键拖动旋转镜头",
                "滚轮缩放视角",
                "左键点击物品进行调查",
                "Tab 查看调查笔记",
                "Esc 退出观察或对话",
                "F 恢复默认镜头"
            };

            db.entries = new List<InteractionEntryData>
            {
                Entry("desk_main", "书桌", "一张旧书桌，桌面被反复擦拭过，边角有一道深深的刻痕。抽屉半开着，里面塞着几张没写完的信纸。",
                    "clue_letter", "信纸上的落款被反复划掉，只剩下一个模糊的姓氏。"),
                Entry("desk_note", "桌上的笔记本", "一本薄薄的笔记本压在信纸下面，封皮被人用指甲掐出了痕迹。",
                    "clue_note", "笔记本最后几页写着一个反复出现的名字，笔迹越来越用力。", InteractionKind.Pickup, "item_notebook"),
                Entry("wardrobe_main", "衣柜", "高大的木质衣柜，柜门关得很紧。其中一扇门缝里夹着一小截布料的边角。",
                    "clue_wardrobe", "衣柜最里侧挂着一件不属于这间屋子的旧外套，口袋里有一张去往城里的旧车票。"),
                Entry("bed_main", "床", "床铺整理得一丝不苟，像很久没有人睡过，又像刚刚被人刻意抚平。",
                    "clue_bed", "枕头下面有明显的压痕，床单是新换的，边角却还没有塞好。",
                    InteractionKind.Inspect, "", "（记忆）你在这张床上发过一场高烧。有人整夜坐在床边，用手背试你额头的温度。\n天亮时那个人已经走了，只在枕边留下一枚纽扣。"),
                Entry("low_cabinet", "矮柜", "矮柜上落了一层薄灰，只有一处被反复擦拭过的痕迹。",
                    "clue_cabinet", "矮柜抽屉里放着一把钥匙，钥匙柄上刻着一个数字：7。"),
                Entry("desk_chair", "椅子", "一把普通的木椅，离书桌的距离比正常使用时要远一些。", "", ""),
                Entry("nightstand", "床头柜", "床头柜上放着一盏小灯，灯罩内侧有被熏黑的痕迹。", "", ""),
                Entry("window", "窗", "窗外的雨一直没有停。玻璃上有雾气，像是有人把手贴在上面很久。", "", ""),
                Entry("npc_housekeeper", "女管家", "她站在门边，看着你的动作，像是早就知道你会来。", "", "", InteractionKind.Npc)
            };

            db.items = new List<ItemData>
            {
                new ItemData
                {
                    id = "item_notebook",
                    displayName = "笔记本",
                    description = "一本薄薄的笔记本，最后几页写着一个反复出现的名字。",
                    iconGlyph = "▤",
                    iconColor = new Color(0.95f, 0.85f, 0.55f),
                    usableInDialogue = true
                }
            };

            var memoryEvent = new EventRuleData
            {
                id = "event_memory_first",
                displayName = "第一段记忆 · 雨夜",
                requiredEntryIds = new List<string> { "desk_main", "desk_note" },
                requiredItemIds = new List<string> { "item_notebook" },
                requiredClueIds = new List<string> { "clue_letter" },
                requiredNpcTalks = 1,
                completedObjective = "你已经拼出第一段记忆，可以继续检查房间的其他角落。",
                memoryTitle = "记忆片段 · 雨夜",
                memoryText = "……那年雨很大。走廊尽头的房间一直锁着，有人把信从门缝塞进去，又从里面把门顶住。\n你没有看清那个人的脸，只记得地上有一小片被打湿的纸。",
                unlockedClueId = "clue_memory_rain",
                unlockedClueText = "雨夜那天，房间里不止一个人。",
                oneShot = true
            };

            var roomEvent = new EventRuleData
            {
                id = "event_room_surveyed",
                displayName = "房间已被看遍",
                requiredEntryIds = new List<string> { "bed_main", "wardrobe_main", "low_cabinet" },
                completedObjective = "房间的角落都看过了。也许该把线索串起来。",
                memoryTitle = "调查记录",
                memoryText = "床、衣柜、矮柜——这三处都在说谎。有人想让这间屋子看起来像没有人住过。",
                unlockedClueId = "clue_room_lies",
                unlockedClueText = "房间被人刻意整理过，时间就在最近。",
                oneShot = true
            };

            db.events = new List<EventRuleData> { memoryEvent, roomEvent };

            // --- AI experiment: memory resource + independent event (does not touch the two above) ---
            db.memories = new List<MemoryResourceData>
            {
                new MemoryResourceData
                {
                    id = "memory_desk_revisit",
                    displayName = "笔记本的页角",
                    title = "记忆片段 · 被划掉的名字",
                    text = "笔记的页角留下了一种反复练习签名的痕迹。它与桌上信纸的划痕似乎有关，但仍不足以确认写信人。",
                    anchorEntryId = "desk_main",
                    requiredEntryIds = new List<string> { "desk_main", "desk_note" },
                    requiredItemIds = new List<string> { "item_notebook" },
                    requiredClueIds = new List<string> { "clue_letter" },
                    fictionalTestContent = true
                }
            };

            var revisitEvent = new EventRuleData
            {
                id = "event_memory_revisit",
                displayName = "重访书桌",
                requiredClueIds = new List<string> { "clue_memory_desk_revisit" },
                completedObjective = "你确认了信与笔记之间的联系，但写信人的身份仍未确定。",
                memoryTitle = "调查记录",
                memoryText = "同一处划痕，两次落笔。这间屋子里确实有人想藏起一个名字。",
                oneShot = true
            };
            db.events.Add(revisitEvent);

            if (isNew) AssetDatabase.CreateAsset(db, DatabasePath);
            EditorUtility.SetDirty(db);
            return db;
        }

        private static InteractionEntryData Entry(string id, string name, string desc, string clueId, string clueText,
            InteractionKind kind = InteractionKind.Inspect, string itemId = "", string memoryText = "")
        {
            return new InteractionEntryData
            {
                id = id,
                displayName = name,
                description = desc,
                kind = kind,
                clueId = clueId,
                clueText = clueText,
                grantedItemId = itemId,
                memoryText = memoryText
            };
        }

        // ------------------------------------------------------------------ scene

        private static Scene BuildScene(Dictionary<string, GameObject> prefabs, MatSet mats, PrototypeRoomDatabase db)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Vector3 roomSize = RoomSize;
            Vector3 roomCenter = RoomCenter;

            // Floor
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(roomCenter.x, -0.1f, roomCenter.z);
            floor.transform.localScale = new Vector3(roomSize.x, 0.2f, roomSize.z);
            floor.GetComponent<Renderer>().sharedMaterial = mats.floor;

            // Back wall (z+)
            var backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.name = "Wall_Back";
            backWall.transform.position = new Vector3(roomCenter.x, roomSize.y * 0.5f, roomSize.z * 0.5f + 0.1f);
            backWall.transform.localScale = new Vector3(roomSize.x + 0.4f, roomSize.y, 0.2f);
            backWall.GetComponent<Renderer>().sharedMaterial = mats.wall;
            backWall.AddComponent<WallFader>();

            // Left wall (x-)
            var leftWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWall.name = "Wall_Left";
            leftWall.transform.position = new Vector3(-roomSize.x * 0.5f - 0.1f, roomSize.y * 0.5f, roomCenter.z);
            leftWall.transform.localScale = new Vector3(0.2f, roomSize.y, roomSize.z);
            leftWall.GetComponent<Renderer>().sharedMaterial = mats.wall;
            leftWall.AddComponent<WallFader>();

            // Wall trim so the cutaway reads as a room
            var trim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trim.name = "Wall_Trim";
            trim.transform.position = new Vector3(roomCenter.x, roomSize.y - 0.06f, roomSize.z * 0.5f + 0.1f);
            trim.transform.localScale = new Vector3(roomSize.x + 0.4f, 0.12f, 0.24f);
            trim.GetComponent<Renderer>().sharedMaterial = mats.woodDark;

            // Invisible boundaries on the open (cutaway) sides so the player cannot leave the room.
            CreateBoundary("Boundary_Front", new Vector3(roomCenter.x, 2f, -roomSize.z * 0.5f - 0.15f),
                new Vector3(roomSize.x + 0.6f, 4f, 0.2f));
            CreateBoundary("Boundary_Right", new Vector3(roomSize.x * 0.5f + 0.15f, 2f, roomCenter.z),
                new Vector3(0.2f, 4f, roomSize.z + 0.6f));

            // Furniture instances
            GameObject bed = Place(prefabs["Bed"], new Vector3(-2.5f, 0f, 1.55f), 0f);
            GameObject nightstand = Place(prefabs["Nightstand"], new Vector3(-1.15f, 0f, 2.55f), 0f);
            GameObject wardrobe = Place(prefabs["Wardrobe"], new Vector3(-3.62f, 0f, -1.0f), 90f);
            GameObject desk = Place(prefabs["Desk"], new Vector3(1.7f, 0f, 2.55f), 0f);
            GameObject chair = Place(prefabs["Chair"], new Vector3(1.7f, 0f, 1.72f), 180f);
            GameObject cabinet = Place(prefabs["LowCabinet"], new Vector3(-0.5f, 0f, 2.72f), 0f);
            GameObject rug = Place(prefabs["Rug"], new Vector3(0.25f, 0f, -0.3f), 0f);
            GameObject window = Place(prefabs["Window"], new Vector3(2.65f, 1.75f, 2.98f), 0f);
            GameObject notebook = Place(prefabs["Notebook"], new Vector3(1.35f, 0.81f, 2.42f), 24f);
            GameObject lamp = Place(prefabs["DeskLamp"], new Vector3(2.25f, 0.81f, 2.55f), 0f);
            GameObject books = Place(prefabs["Books"], new Vector3(0.95f, 0.81f, 2.62f), -12f);
            GameObject plant = Place(prefabs["Plant"], new Vector3(3.42f, 0f, 2.45f), 0f);
            GameObject npc = Place(prefabs["Npc"], new Vector3(2.55f, 0f, -1.95f), 200f);

            // Notebook must disappear once picked up.
            var noteInteractable = notebook.GetComponent<Interactable>();
            noteInteractable.hideWhenConsumed = true;
            noteInteractable.visualRoot = notebook.transform.Find("VisualModel").gameObject;
            noteInteractable.inspectDistance = 2.6f;
            noteInteractable.inspectDistance = 2.6f;

            // Player
            var playerGo = new GameObject("Player");
            playerGo.transform.position = new Vector3(0.2f, 0.2f, -1.7f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.7f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.85f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;

            var visual = new GameObject("PlayerVisual");
            visual.transform.SetParent(playerGo.transform, false);
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(capsule.GetComponent<Collider>());
            capsule.transform.SetParent(visual.transform, false);
            capsule.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            capsule.transform.localScale = new Vector3(0.55f, 0.85f, 0.55f);
            capsule.GetComponent<Renderer>().sharedMaterial = mats.player;

            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(visual.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.15f, 0.28f);
            nose.transform.localScale = new Vector3(0.16f, 0.12f, 0.2f);
            nose.GetComponent<Renderer>().sharedMaterial = mats.paper;

            var player = playerGo.AddComponent<ExplorationPlayer>();
            player.visualRoot = visual.transform;

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.11f, 0.15f);
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0f, 7f, -8f);
            camGo.transform.rotation = Quaternion.Euler(36f, 35f, 0f);

            var rig = camGo.AddComponent<OrbitCameraRig>();
            rig.target = playerGo.transform;
            rig.yaw = 35f;
            rig.pitch = 36f;
            rig.distance = 9.5f;
            rig.minDistance = 4f;
            rig.maxDistance = 14f;
            rig.roomCenter = roomCenter;
            rig.roomSize = new Vector3(roomSize.x + 8f, 6f, roomSize.z + 10f);

            // Lights
            var dirGo = new GameObject("Directional Light");
            var dir = dirGo.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = new Color(1f, 0.96f, 0.88f);
            dir.intensity = 1.15f;
            dir.shadows = LightShadows.Soft;
            dirGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            var fillGo = new GameObject("Room Fill Light");
            fillGo.transform.position = new Vector3(0f, 2.6f, 0f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.85f, 0.88f, 1f);
            fill.intensity = 1.1f;
            fill.range = 12f;
            fill.shadows = LightShadows.None;

            // Systems
            var systems = new GameObject("PrototypeSystems");
            var state = systems.AddComponent<PrototypeGameState>();
            var ui = systems.AddComponent<PrototypeUI>();
            var interaction = systems.AddComponent<InteractionService>();
            var inspect = systems.AddComponent<InspectModeController>();
            var ai = systems.AddComponent<AIDialogueService>();
            var events = systems.AddComponent<InvestigationEventService>();
            var inventory = systems.AddComponent<InventoryService>();
            var dispatcher = systems.AddComponent<AIActionDispatcher>();
            var memories = systems.AddComponent<MemoryResourceRegistry>();
            systems.AddComponent<AIExperimentDebugPanel>();
            systems.AddComponent<PlayModeProbe>();

            var bootstrap = systems.AddComponent<PrototypeBootstrap>();
            bootstrap.database = db;
            bootstrap.state = state;
            bootstrap.ui = ui;
            bootstrap.interaction = interaction;
            bootstrap.inspect = inspect;
            bootstrap.cameraRig = rig;
            bootstrap.ai = ai;
            bootstrap.events = events;
            bootstrap.dispatcher = dispatcher;
            bootstrap.memories = memories;
            bootstrap.inventory = inventory;
            bootstrap.player = player;
            bootstrap.mainCamera = cam;

            interaction.pickingCamera = cam;
            ai.providerMode = "mock";
            ai.httpEndpoint = "http://127.0.0.1:56789/mcp";

            var probe = systems.GetComponent<PlayModeProbe>();
            if (probe != null) probe.enabled = true;

            // Keep names tidy in the hierarchy
            bed.name = "Furniture_Bed";
            chair.name = "Furniture_Chair";
            rug.name = "Furniture_Rug";
            window.name = "Furniture_Window";

            return scene;
        }

        private static GameObject Place(GameObject prefab, Vector3 position, float yaw)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        /// <summary>Invisible collider used to keep the player inside the cutaway room.</summary>
        private static void CreateBoundary(string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == ScenePath) { found = true; break; }
            }
            if (!found)
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log("[Builder] added scene to build settings");
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
#endif
