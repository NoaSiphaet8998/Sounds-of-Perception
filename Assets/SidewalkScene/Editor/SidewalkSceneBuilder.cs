using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// 選單：Tools ▸ Sidewalk Scene ▸ Build Scene
/// 一鍵生成戶外人行道場景（馬路、路緣、人行道地磚、斑馬線、建築立面、路燈、行道樹、長椅、垃圾桶、消防栓、護欄柱、第一人稱玩家）。
/// 支援 Built-in 與 URP（HDRP 也能建，但燈光強度需另調）。
/// 重複執行會覆蓋 Assets/SidewalkScene/Sidewalk.unity 與 Generated 資料夾內生成的材質。
/// </summary>
public static class SidewalkSceneBuilder
{
    const string Root = "Assets/SidewalkScene";
    const string GenDir = Root + "/Generated";
    const string ScenePath = Root + "/Sidewalk.unity";

    // 尺寸（公尺）
    const float L = 64f;            // 街道長度（沿 X 軸）
    const float RoadHalf = 4f;      // 馬路半寬（雙向兩線道，總寬 8m）
    const float CurbW = 0.25f;      // 路緣石寬
    const float CurbTop = 0.17f;    // 路緣石頂高
    const float SidewalkW = 4f;     // 人行道寬
    const float SidewalkTop = 0.15f;// 人行道面高
    static float SidewalkInner => RoadHalf + CurbW;          // 4.25
    static float SidewalkCenter => SidewalkInner + SidewalkW / 2f; // 6.25
    static float FacadeZ => SidewalkInner + SidewalkW;       // 8.25

    static Shader litShader;
    static System.Random rng;
    static Dictionary<string, Material> mats;

    [MenuItem("Tools/Sidewalk Scene/Build Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolder(Root);
        EnsureFolder(GenDir);
        litShader = FindLitShader();
        rng = new System.Random(20261211);
        mats = new Dictionary<string, Material>();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        BuildLighting();
        var street = new GameObject("Street").transform;
        BuildGround(street);
        BuildRoad(street);
        foreach (int s in new[] { -1, 1 })
        {
            var side = new GameObject(s > 0 ? "North Side" : "South Side").transform;
            side.SetParent(street, false);
            BuildSidewalk(side, s);
            BuildBuildings(side, s);
            BuildFurniture(side, s);
        }
        BuildPlayer();

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.Refresh();
        Debug.Log("[SidewalkScene] 場景完成：" + ScenePath + "（按 Play，WASD 走、滑鼠看、Shift 跑、Esc 放開滑鼠）");
    }

    // ───────────────────────── 光線與環境 ─────────────────────────
    static void BuildLighting()
    {
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.86f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
        RenderSettings.sun = sun;

        try
        {
            var sky = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (sky != null) RenderSettings.skybox = sky;
        }
        catch (Exception) { /* 有些管線沒有內建天空盒，略過 */ }

        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.007f;
        RenderSettings.fogColor = new Color(0.74f, 0.79f, 0.84f);
    }

    // ───────────────────────── 地面 / 馬路 ─────────────────────────
    static void BuildGround(Transform parent)
    {
        Box("Ground", parent, new Vector3(0f, -0.3f, 0f), new Vector3(160f, 0.4f, 160f),
            Mat("Ground", new Color(0.33f, 0.37f, 0.28f), smooth: 0.05f));
    }

    static void BuildRoad(Transform parent)
    {
        var road = new GameObject("Road").transform;
        road.SetParent(parent, false);

        var asphaltTex = MakeTexture("T_Asphalt", 256, AsphaltPixel);
        var asphalt = Mat("Asphalt", Color.white, asphaltTex, new Vector2(4f, 4f), 0.12f);
        for (float x = -L / 2f; x < L / 2f; x += 8f)
            Box("Asphalt", road, new Vector3(x + 4f, -0.1f, 0f), new Vector3(8f, 0.2f, RoadHalf * 2f), asphalt);

        var marks = new GameObject("Markings").transform;
        marks.SetParent(road, false);
        var white = Mat("Paint_White", new Color(0.93f, 0.93f, 0.9f), smooth: 0.3f);
        var yellow = Mat("Paint_Yellow", new Color(0.96f, 0.76f, 0.12f), smooth: 0.3f);
        const float y = 0.005f, t = 0.01f;

        // 路邊白線
        foreach (int s in new[] { -1, 1 })
            Box("EdgeLine", marks, new Vector3(0f, y, s * (RoadHalf - 0.3f)), new Vector3(L, t, 0.12f), white, false);

        // 中央雙黃線（斑馬線處中斷）
        float segLen = L / 2f - 2.5f;
        foreach (int dirX in new[] { -1, 1 })
            foreach (float zz in new[] { -0.12f, 0.12f })
                Box("CenterLine", marks, new Vector3(dirX * (2.5f + segLen / 2f), y, zz), new Vector3(segLen, t, 0.1f), yellow, false);

        // 停止線（靠右行駛）
        Box("StopLine", marks, new Vector3(-2.9f, y, -(RoadHalf + 0.2f) / 2f), new Vector3(0.4f, t, RoadHalf - 0.4f), white, false);
        Box("StopLine", marks, new Vector3(2.9f, y, (RoadHalf + 0.2f) / 2f), new Vector3(0.4f, t, RoadHalf - 0.4f), white, false);

        // 斑馬線
        for (int i = 0; i < 8; i++)
            Box("Zebra", marks, new Vector3(0f, y + 0.001f, -3.15f + i * 0.9f), new Vector3(4f, t, 0.45f), white, false);
    }

    // ───────────────────────── 人行道 ─────────────────────────
    static void BuildSidewalk(Transform parent, int s)
    {
        var walk = new GameObject("Sidewalk").transform;
        walk.SetParent(parent, false);

        var curb = Mat("Curb", new Color(0.72f, 0.71f, 0.68f), smooth: 0.1f);
        float curbH = CurbTop + 0.05f;
        Box("Curb", walk, new Vector3(0f, CurbTop - curbH / 2f, s * (RoadHalf + CurbW / 2f)), new Vector3(L, curbH, CurbW), curb);

        var tileTex = MakeTexture("T_SidewalkTile", 256, TilePixel);
        var tiles = Mat("SidewalkTile", Color.white, tileTex, new Vector2(4f, 4f), 0.15f);
        float h = SidewalkTop + 0.05f;
        for (float x = -L / 2f; x < L / 2f; x += 4f)
            Box("Paving", walk, new Vector3(x + 2f, SidewalkTop - h / 2f, s * SidewalkCenter), new Vector3(4f, h, SidewalkW), tiles);

        // 導盲磚（黃色帶，沿人行道中段）
        var tactile = Mat("TactileStrip", new Color(0.93f, 0.78f, 0.15f), smooth: 0.1f);
        Box("TactileStrip", walk, new Vector3(0f, SidewalkTop + 0.004f, s * (SidewalkCenter + 0.6f)), new Vector3(L, 0.008f, 0.3f), tactile, false);
        // 斑馬線前的警示磚
        Box("TactileWarning", walk, new Vector3(0f, SidewalkTop + 0.004f, s * (SidewalkInner + 0.35f)), new Vector3(3.6f, 0.008f, 0.6f), tactile, false);
    }

    // ───────────────────────── 建築立面 ─────────────────────────
    static readonly Color[] FacadeColors =
    {
        new Color(0.86f, 0.82f, 0.74f), // 米色
        new Color(0.92f, 0.91f, 0.88f), // 灰白
        new Color(0.70f, 0.45f, 0.36f), // 紅磚色
        new Color(0.60f, 0.66f, 0.70f), // 灰藍
        new Color(0.78f, 0.82f, 0.72f), // 淡綠磁磚
        new Color(0.88f, 0.76f, 0.74f), // 淡粉磁磚
        new Color(0.55f, 0.55f, 0.54f), // 水泥灰
    };
    static readonly Color[] SignColors =
    {
        new Color(0.85f, 0.15f, 0.12f), new Color(0.10f, 0.35f, 0.75f), new Color(0.95f, 0.70f, 0.10f),
        new Color(0.12f, 0.55f, 0.35f), new Color(0.95f, 0.95f, 0.95f), new Color(0.15f, 0.15f, 0.18f),
    };

    static void BuildBuildings(Transform parent, int s)
    {
        var blocks = new GameObject("Buildings").transform;
        blocks.SetParent(parent, false);

        var glass = Mat("Glass_Shop", new Color(0.16f, 0.22f, 0.27f), smooth: 0.92f);
        var window = Mat("Glass_Window", new Color(0.22f, 0.28f, 0.34f), smooth: 0.88f);
        var sill = Mat("Sill", new Color(0.8f, 0.8f, 0.78f), smooth: 0.2f);
        var ac = Mat("AC_Unit", new Color(0.88f, 0.88f, 0.86f), smooth: 0.3f);
        var frame = Mat("Frame_Dark", new Color(0.12f, 0.12f, 0.13f), smooth: 0.4f);

        float x = -L / 2f;
        int idx = 0;
        while (x < L / 2f - 0.5f)
        {
            float w = Range(6f, 11f);
            if (L / 2f - x - w < 4f) w = L / 2f - x;   // 最後一棟吃掉剩下的寬度
            float depth = Range(10f, 14f);
            int floors = rng.Next(2, 7);
            float h = 4f + floors * 3.2f + 0.6f;
            float cx = x + w / 2f;

            var b = new GameObject("Building_" + idx).transform;
            b.SetParent(blocks, false);

            int pick = rng.Next(FacadeColors.Length);
            var facade = Mat("Facade_" + pick, FacadeColors[pick], smooth: 0.15f);

            Box("Body", b, new Vector3(cx, h / 2f - 0.05f, s * (FacadeZ + depth / 2f)), new Vector3(w - 0.1f, h, depth), facade);

            float front = s * (FacadeZ - 0.03f);
            // 一樓店面
            Box("ShopFrame", b, new Vector3(cx, SidewalkTop + 1.5f, s * (FacadeZ - 0.02f)), new Vector3(w - 1.4f, 3.0f, 0.05f), frame, false);
            Box("ShopGlass", b, new Vector3(cx, SidewalkTop + 1.45f, front - s * 0.02f), new Vector3(w - 1.6f, 2.8f, 0.04f), glass, false);
            int sc = rng.Next(SignColors.Length);
            Box("Sign", b, new Vector3(cx, 3.65f, s * (FacadeZ - 0.08f)), new Vector3(w - 1.0f, 0.6f, 0.12f),
                Mat("Sign_" + sc, SignColors[sc], smooth: 0.4f), false);
            int aw = rng.Next(SignColors.Length);
            Box("Awning", b, new Vector3(cx, 3.2f, s * (FacadeZ - 0.6f)), new Vector3(w - 1.2f, 0.08f, 1.2f),
                Mat("Awning_" + aw, SignColors[aw] * 0.85f, smooth: 0.2f), false);

            // 樓上窗戶
            int nWin = Mathf.Max(1, Mathf.FloorToInt((w - 1f) / 2.2f));
            float spacing = w / nWin;
            for (int f = 0; f < floors; f++)
            {
                float wy = 4f + f * 3.2f + 1.7f;
                for (int i = 0; i < nWin; i++)
                {
                    float wx = x + spacing * (i + 0.5f);
                    Box("Window", b, new Vector3(wx, wy, s * (FacadeZ - 0.02f)), new Vector3(1.1f, 1.5f, 0.05f), window, false);
                    Box("Sill", b, new Vector3(wx, wy - 0.8f, s * (FacadeZ - 0.06f)), new Vector3(1.3f, 0.08f, 0.14f), sill, false);
                    if (rng.NextDouble() < 0.3)
                        Box("AC", b, new Vector3(wx + 0.9f, wy - 0.45f, s * (FacadeZ - 0.2f)), new Vector3(0.7f, 0.45f, 0.35f), ac, false);
                }
            }
            // 女兒牆壓頂
            Box("Parapet", b, new Vector3(cx, h - 0.2f, s * (FacadeZ - 0.08f)), new Vector3(w - 0.1f, 0.3f, 0.2f), sill, false);

            x += w;
            idx++;
        }
    }

    // ───────────────────────── 街道設施 ─────────────────────────
    static void BuildFurniture(Transform parent, int s)
    {
        var furn = new GameObject("Street Furniture").transform;
        furn.SetParent(parent, false);

        var metal = Mat("Metal_Dark", new Color(0.17f, 0.18f, 0.19f), smooth: 0.5f);
        var lampGlow = Mat("Lamp_Glow", new Color(1f, 0.93f, 0.8f), smooth: 0.6f, emission: new Color(1f, 0.85f, 0.6f) * 2f);
        var bark = Mat("Bark", new Color(0.30f, 0.22f, 0.16f), smooth: 0.05f);
        var leafA = Mat("Leaves_A", new Color(0.22f, 0.42f, 0.18f), smooth: 0.1f);
        var leafB = Mat("Leaves_B", new Color(0.30f, 0.50f, 0.22f), smooth: 0.1f);
        var soil = Mat("Soil", new Color(0.20f, 0.15f, 0.11f), smooth: 0f);
        var wood = Mat("Wood", new Color(0.55f, 0.38f, 0.22f), smooth: 0.25f);
        var binGreen = Mat("Bin_Green", new Color(0.12f, 0.30f, 0.22f), smooth: 0.35f);
        var red = Mat("Hydrant_Red", new Color(0.75f, 0.1f, 0.08f), smooth: 0.45f);
        var bollardYellow = Mat("Bollard_Yellow", new Color(0.95f, 0.75f, 0.1f), smooth: 0.3f);

        float g = SidewalkTop;

        // 路燈
        foreach (float lx in new[] { -24f, -8f, 8f, 24f })
        {
            float z = s * (SidewalkInner + 0.4f);
            var lamp = new GameObject("StreetLamp").transform;
            lamp.SetParent(furn, false);
            Cyl("Base", lamp, new Vector3(lx, g + 0.2f, z), 0.15f, 0.4f, metal);
            Cyl("Pole", lamp, new Vector3(lx, g + 2.8f, z), 0.08f, 5.6f, metal);
            Box("Arm", lamp, new Vector3(lx, g + 5.5f, z - s * 0.6f), new Vector3(0.08f, 0.08f, 1.2f), metal, false);
            Box("Head", lamp, new Vector3(lx, g + 5.45f, z - s * 1.15f), new Vector3(0.3f, 0.12f, 0.55f), lampGlow, false);
            var lightGo = new GameObject("LampLight");
            lightGo.transform.SetParent(lamp, false);
            lightGo.transform.position = new Vector3(lx, g + 5.2f, z - s * 1.15f);
            var pl = lightGo.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.range = 14f;
            pl.intensity = 1.5f;
            pl.color = new Color(1f, 0.85f, 0.65f);
            pl.shadows = LightShadows.None;

            // 路燈旁的垃圾桶
            Cyl("TrashBin", furn, new Vector3(lx + 1.2f, g + 0.45f, s * (SidewalkInner + 0.45f)), 0.25f, 0.9f, binGreen);
            Cyl("TrashLid", furn, new Vector3(lx + 1.2f, g + 0.92f, s * (SidewalkInner + 0.45f)), 0.27f, 0.05f, metal, false);
        }

        // 行道樹
        foreach (float tx in new[] { -28f, -20f, -12f, -4f, 4f, 12f, 20f, 28f })
        {
            float z = s * (SidewalkInner + 0.8f);
            var tree = new GameObject("StreetTree").transform;
            tree.SetParent(furn, false);
            Box("TreePit", tree, new Vector3(tx, g + 0.003f, z), new Vector3(1.3f, 0.006f, 1.3f), soil, false);
            Cyl("Trunk", tree, new Vector3(tx, g + 1.5f, z), 0.14f, 3.0f, bark);
            for (int i = 0; i < 3; i++)
            {
                float d = Range(2.2f, 3.2f);
                var c = new Vector3(tx + Range(-0.5f, 0.5f), g + 3.6f + Range(0f, 0.8f), z + Range(-0.5f, 0.5f));
                Sphere("Canopy", tree, c, d, i % 2 == 0 ? leafA : leafB);
            }
        }

        // 長椅（背靠建築、面向馬路）
        foreach (float bx in new[] { -16f, 16f })
        {
            float z = s * (FacadeZ - 0.85f);
            var bench = new GameObject("Bench").transform;
            bench.SetParent(furn, false);
            Box("Seat", bench, new Vector3(bx, g + 0.45f, z), new Vector3(1.8f, 0.06f, 0.45f), wood);
            Box("Back", bench, new Vector3(bx, g + 0.75f, z + s * 0.22f), new Vector3(1.8f, 0.4f, 0.05f), wood);
            Box("LegL", bench, new Vector3(bx - 0.75f, g + 0.21f, z), new Vector3(0.06f, 0.42f, 0.45f), metal, false);
            Box("LegR", bench, new Vector3(bx + 0.75f, g + 0.21f, z), new Vector3(0.06f, 0.42f, 0.45f), metal, false);
        }

        // 斑馬線兩側護欄柱
        foreach (float px in new[] { -2.3f, 2.3f })
        {
            Cyl("Bollard", furn, new Vector3(px, g + 0.45f, s * (SidewalkInner + 0.3f)), 0.08f, 0.9f, metal);
            Cyl("BollardBand", furn, new Vector3(px, g + 0.78f, s * (SidewalkInner + 0.3f)), 0.085f, 0.1f, bollardYellow, false);
        }

        // 消防栓（只放一側）
        if (s > 0)
        {
            var hyd = new GameObject("FireHydrant").transform;
            hyd.SetParent(furn, false);
            Vector3 p = new Vector3(14f, g, SidewalkInner + 0.5f);
            Cyl("Body", hyd, p + Vector3.up * 0.3f, 0.12f, 0.6f, red);
            Sphere("Cap", hyd, p + Vector3.up * 0.6f, 0.26f, red, false);
            Box("Nozzles", hyd, p + Vector3.up * 0.42f, new Vector3(0.42f, 0.1f, 0.1f), red, false);
        }
    }

    // ───────────────────────── 玩家 ─────────────────────────
    static void BuildPlayer()
    {
        var player = new GameObject("Player");
        player.transform.position = new Vector3(-28f, SidewalkTop + 0.02f, SidewalkCenter);
        player.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // 面向 +X，沿街道走
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.75f;
        cc.radius = 0.3f;
        cc.center = new Vector3(0f, 0.875f, 0f);
        cc.stepOffset = 0.35f;
        cc.slopeLimit = 45f;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 500f;
        cam.fieldOfView = 65f;
        camGo.AddComponent<AudioListener>();

        var fpc = player.AddComponent<SimpleFirstPersonController>();
        fpc.cameraTransform = camGo.transform;
    }

    // ───────────────────────── 工具函式 ─────────────────────────
    static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material mat, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        return Setup(go, name, parent, center, size, mat, collider);
    }

    static GameObject Cyl(string name, Transform parent, Vector3 center, float radius, float height, Material mat, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        return Setup(go, name, parent, center, new Vector3(radius * 2f, height / 2f, radius * 2f), mat, collider);
    }

    static GameObject Sphere(string name, Transform parent, Vector3 center, float diameter, Material mat, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        return Setup(go, name, parent, center, Vector3.one * diameter, mat, collider);
    }

    static GameObject Setup(GameObject go, string name, Transform parent, Vector3 center, Vector3 scale, Material mat, bool collider)
    {
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
        }
        go.isStatic = true;
        return go;
    }

    static Shader FindLitShader()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        Shader s = null;
        if (rp == null)
        {
            s = Shader.Find("Standard");
        }
        else
        {
            string n = rp.GetType().Name;
            if (n.Contains("HD")) s = Shader.Find("HDRP/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Simple Lit");
        }
        if (s == null) s = Shader.Find("Standard");
        return s;
    }

    static Material Mat(string key, Color color, Texture2D tex = null, Vector2? tiling = null, float smooth = 0.2f, Color? emission = null)
    {
        if (mats.TryGetValue(key, out var cached)) return cached;

        var m = new Material(litShader) { name = key };
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, color);
        if (tex != null)
        {
            foreach (var p in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" })
            {
                if (!m.HasProperty(p)) continue;
                m.SetTexture(p, tex);
                m.SetTextureScale(p, tiling ?? Vector2.one);
            }
        }
        foreach (var p in new[] { "_Smoothness", "_Glossiness" })
            if (m.HasProperty(p)) m.SetFloat(p, smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        AssetDatabase.CreateAsset(m, GenDir + "/" + key + ".mat");
        mats[key] = m;
        return m;
    }

    static Texture2D MakeTexture(string key, int size, Func<int, int, int, Color> pixel)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = key };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = pixel(x, y, size);
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, GenDir + "/" + key + ".asset");
        return tex;
    }

    // 柏油：細顆粒雜訊 + 大面積明暗
    static Color AsphaltPixel(int x, int y, int size)
    {
        float big = Mathf.PerlinNoise(x * 0.02f + 3.1f, y * 0.02f + 7.7f) * 0.05f;
        float grain = (float)rng.NextDouble() * 0.07f;
        float v = 0.15f + big + grain;
        return new Color(v, v, v * 1.03f, 1f);
    }

    // 人行道地磚：一張貼圖 = 1m，含 2×2 塊 50cm 磚與溝縫
    static Color TilePixel(int x, int y, int size)
    {
        int tile = size / 2;
        int lx = x % tile, ly = y % tile;
        bool grout = lx < 3 || ly < 3 || lx > tile - 4 || ly > tile - 4;
        if (grout) return new Color(0.36f, 0.35f, 0.33f, 1f);
        int tid = (x / tile) + (y / tile) * 2;
        float shade = (tid % 3) * 0.025f - 0.025f;
        float n = Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.05f + (float)rng.NextDouble() * 0.03f;
        float v = 0.6f + shade + n;
        return new Color(v * 1.02f, v, v * 0.95f, 1f);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string name = Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
