using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 選單：Tools ▸ Grassland Scene ▸ Build Scene
/// 生成類似擎天崗的大草原：起伏草坡、可站上去的小山丘、石板步道、遠方山稜、短草＋芒草（會隨風擺動）、
/// 吃草的水牛、散落的石頭、霧氣，以及第一人稱玩家（站在小山丘頂）。
/// 需要專案裡已有 SimpleFirstPersonController.cs（人行道場景附的那支）。
/// 重複執行會覆蓋 Assets/GrasslandScene/Grassland.unity 與 Generated 資料夾內生成的資產。
/// </summary>
public static class GrasslandSceneBuilder
{
    const string Root = "Assets/GrasslandScene";
    const string Gen = Root + "/Generated";
    const string ScenePath = Root + "/Grassland.unity";

    const float Size = 1200f;     // 地形邊長（公尺）
    const float MaxH = 200f;      // 最大高度（公尺）
    const int HRes = 1025;        // 高度圖解析度
    const int ARes = 1024;        // 地表材質與草的解析度（約 1.2m 一格）

    static readonly Vector2 HillUV = new Vector2(0.45f, 0.45f);   // 玩家站的小山丘
    static readonly Vector2[] PathUV =
    {
        new Vector2(0.30f, 0.18f), new Vector2(0.36f, 0.30f), new Vector2(0.42f, 0.40f),
        new Vector2(0.45f, 0.45f), new Vector2(0.50f, 0.52f), new Vector2(0.58f, 0.58f),
        new Vector2(0.66f, 0.63f), new Vector2(0.76f, 0.70f),
    };

    static System.Random rng;
    static Shader litShader;
    static Dictionary<string, Material> mats;
    static Vector2[,] stonePts;

    [MenuItem("Tools/Grassland Scene/Build Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolder(Root);
        EnsureFolder(Gen);
        rng = new System.Random(4927);
        litShader = FindLitShader();
        mats = new Dictionary<string, Material>();
        stonePts = null;

        try
        {
            EditorUtility.DisplayProgressBar("Grassland", "建立新場景…", 0.05f);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();

            EditorUtility.DisplayProgressBar("Grassland", "計算地形高度…", 0.15f);
            var td = new TerrainData();
            td.heightmapResolution = HRes;               // 先設解析度再設尺寸
            td.size = new Vector3(Size, MaxH, Size);
            td.SetHeights(0, 0, GenerateHeights());

            EditorUtility.DisplayProgressBar("Grassland", "繪製草地與步道…", 0.4f);
            td.alphamapResolution = ARes;
            td.terrainLayers = CreateLayers();
            float[,] steep = ComputeSteepness(td);
            td.SetAlphamaps(0, 0, GenerateSplat(steep));

            EditorUtility.DisplayProgressBar("Grassland", "種草和芒草…", 0.6f);
            SetupGrass(td, steep);

            AssetDatabase.CreateAsset(td, Gen + "/GrasslandTerrain.asset");

            var tgo = Terrain.CreateTerrainGameObject(td);
            tgo.name = "Grassland Terrain";
            tgo.transform.position = new Vector3(-Size / 2f, 0f, -Size / 2f);
            var terrain = tgo.GetComponent<Terrain>();
            var tm = CreateTerrainMaterial();
            if (tm != null) terrain.materialTemplate = tm;
            terrain.detailObjectDistance = 130f;
            terrain.detailObjectDensity = 1f;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 500f;

            EditorUtility.DisplayProgressBar("Grassland", "放水牛和石頭…", 0.85f);
            BuildProps(terrain);
            BuildWind();
            BuildPlayer(terrain);

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[GrasslandScene] 場景完成：" + ScenePath + "（按 Play，WASD 走、滑鼠看、Shift 跑）");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // ───────────────────────── 光線、霧、風 ─────────────────────────
    static void BuildLighting()
    {
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sun.intensity = 1.35f;
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(45f, 125f, 0f);   // 晴朗白天
        RenderSettings.sun = sun;

        try
        {
            var sky = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (sky != null) RenderSettings.skybox = sky;
        }
        catch (Exception) { }

        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.fog = true;                        // 只留遠處淡淡的空氣感
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0016f;
        RenderSettings.fogColor = new Color(0.86f, 0.87f, 0.84f);
    }

    static void BuildWind()
    {
        var go = new GameObject("Wind");
        go.transform.rotation = Quaternion.Euler(0f, 60f, 0f);
        var wz = go.AddComponent<WindZone>();
        wz.mode = WindZoneMode.Directional;
        wz.windMain = 0.6f;
        wz.windTurbulence = 0.4f;
    }

    // ───────────────────────── 地形高度 ─────────────────────────
    static float[,] GenerateHeights()
    {
        var h = new float[HRes, HRes];
        for (int z = 0; z < HRes; z++)
            for (int x = 0; x < HRes; x++)
                h[z, x] = HeightAt(x / (float)(HRes - 1), z / (float)(HRes - 1));
        return h;
    }

    static float HeightAt(float u, float v)
    {
        float dc = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
        float rolling = Mathf.Max(0f, Fbm(u * 4f + 11.3f, v * 4f + 5.7f, 4) - 0.3f) * 0.12f;   // 和緩起伏 約 0–10m
        float small = Fbm(u * 18f + 2.1f, v * 18f + 8.4f, 3) * 0.008f;                           // 小地貌
        float dh = (u - HillUV.x) * (u - HillUV.x) + (v - HillUV.y) * (v - HillUV.y);
        float hill = 0.065f * Mathf.Exp(-dh / (2f * 0.035f * 0.035f));                            // 小山丘 約 13m
        float mtn = Smooth(0.27f, 0.47f, dc) * (0.3f + 0.7f * Fbm(u * 3f + 40f, v * 3f + 17f, 5)) * 0.75f; // 遠山
        return Mathf.Clamp01(0.05f + rolling + small + hill + mtn);
    }

    static float[,] ComputeSteepness(TerrainData td)
    {
        var s = new float[ARes, ARes];
        for (int z = 0; z < ARes; z++)
            for (int x = 0; x < ARes; x++)
                s[z, x] = td.GetSteepness(x / (float)(ARes - 1), z / (float)(ARes - 1));
        return s;
    }

    // ───────────────────────── 地表材質 ─────────────────────────
    static TerrainLayer[] CreateLayers()
    {
        return new[]
        {
            Layer("TL_Grass", MakeTex("T_Grass", 256, GrassPx), 3f),
            Layer("TL_DryGrass", MakeTex("T_DryGrass", 256, DryPx), 3f),
            Layer("TL_StonePath", MakeTex("T_StonePath", 256, StonePx), 2f),
            Layer("TL_Rock", MakeTex("T_Rock", 256, RockPx), 6f),
        };
    }

    static TerrainLayer Layer(string name, Texture2D tex, float tile)
    {
        var l = new TerrainLayer { diffuseTexture = tex, tileSize = new Vector2(tile, tile) };
        l.name = name;
        // 乾燥、不反光
        l.smoothness = 0f;
        l.metallic = 0f;
        l.specular = Color.black;
        AssetDatabase.CreateAsset(l, Gen + "/" + name + ".terrainlayer");
        return l;
    }

    static float[,,] GenerateSplat(float[,] steep)
    {
        var a = new float[ARes, ARes, 4];
        for (int z = 0; z < ARes; z++)
        {
            for (int x = 0; x < ARes; x++)
            {
                float u = x / (float)(ARes - 1), v = z / (float)(ARes - 1);
                float dc = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                float rock = Smooth(26f, 38f, steep[z, x]);
                float dry = Smooth(0.42f, 0.62f, Mathf.PerlinNoise(u * 9f + 3f, v * 9f + 9f));
                dry = Mathf.Max(dry, Smooth(0.3f, 0.45f, dc) * 0.6f);
                float p = 1f - Smooth(0.9f, 1.6f, PathDist(u, v));

                float w0 = (1f - dry) * (1f - rock) * (1f - p);
                float w1 = dry * (1f - rock) * (1f - p);
                float w2 = p;
                float w3 = rock * (1f - p);
                float sum = w0 + w1 + w2 + w3 + 1e-5f;
                a[z, x, 0] = w0 / sum; a[z, x, 1] = w1 / sum; a[z, x, 2] = w2 / sum; a[z, x, 3] = w3 / sum;
            }
        }
        return a;
    }

    // ───────────────────────── 草與芒草 ─────────────────────────
    static void SetupGrass(TerrainData td, float[,] steep)
    {
        var shortTex = MakeBladeTex("T_GrassBlades", false);
        var tallTex = MakeBladeTex("T_SilverGrass", true);

        var shortP = new DetailPrototype
        {
            prototypeTexture = shortTex,
            usePrototypeMesh = false,
            useInstancing = false,
            renderMode = DetailRenderMode.Grass,
            minWidth = 0.5f, maxWidth = 1.0f,
            minHeight = 0.25f, maxHeight = 0.6f,
            noiseSpread = 0.3f,
            healthyColor = new Color(0.56f, 0.66f, 0.32f),
            dryColor = new Color(0.80f, 0.74f, 0.45f),
        };
        var tallP = new DetailPrototype
        {
            prototypeTexture = tallTex,
            usePrototypeMesh = false,
            useInstancing = false,
            renderMode = DetailRenderMode.Grass,
            minWidth = 0.6f, maxWidth = 1.0f,
            minHeight = 0.8f, maxHeight = 1.5f,
            noiseSpread = 0.5f,
            healthyColor = new Color(0.88f, 0.85f, 0.74f),
            dryColor = new Color(0.76f, 0.70f, 0.55f),
        };

        td.SetDetailResolution(ARes, 32);
        td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        td.detailPrototypes = new[] { shortP, tallP };

        var shortL = new int[ARes, ARes];
        var tallL = new int[ARes, ARes];
        for (int z = 0; z < ARes; z++)
        {
            for (int x = 0; x < ARes; x++)
            {
                float u = x / (float)(ARes - 1), v = z / (float)(ARes - 1);
                float d = PathDist(u, v);
                if (steep[z, x] > 35f || d < 1.3f) continue;

                int c = (int)(4f + 10f * Mathf.PerlinNoise(u * 40f + 1.3f, v * 40f + 7.1f));
                if (d < 2.5f) c /= 2;
                shortL[z, x] = Mathf.Clamp(c, 0, 14);

                float n = Mathf.PerlinNoise(u * 14f + 70f, v * 14f + 30f);
                int t = n > 0.62f ? (int)((n - 0.62f) * 20f) : 0;
                if (d > 1.5f && d < 3.5f && rng.NextDouble() < 0.3) t += 1 + rng.Next(2);
                tallL[z, x] = Mathf.Clamp(t, 0, 4);
            }
        }
        td.SetDetailLayer(0, 0, 0, shortL);
        td.SetDetailLayer(0, 0, 1, tallL);

        td.wavingGrassAmount = 0.4f;
        td.wavingGrassSpeed = 0.5f;
        td.wavingGrassStrength = 0.5f;
        td.wavingGrassTint = new Color(0.8f, 0.85f, 0.7f);
    }

    static Texture2D MakeBladeTex(string key, bool plume)
    {
        const int s = 128;
        var clear = plume ? new Color(0.8f, 0.78f, 0.7f, 0f) : new Color(0.6f, 0.7f, 0.5f, 0f);
        var px = new Color[s * s];
        for (int i = 0; i < px.Length; i++) px[i] = clear;

        Color baseCol = plume ? new Color(0.55f, 0.58f, 0.42f) : new Color(0.50f, 0.58f, 0.40f);
        Color tipCol = plume ? new Color(0.80f, 0.78f, 0.62f) : new Color(0.88f, 0.92f, 0.72f);
        Color plumeCol = new Color(0.95f, 0.92f, 0.85f);

        int blades = plume ? 12 : 36;
        for (int b = 0; b < blades; b++)
        {
            float bx = Range(14f, 114f);
            float bh = plume ? Range(80f, 124f) : Range(50f, 124f);
            float lean = Range(-18f, 18f);
            float w0 = Range(1.2f, 2.6f);
            for (int t = 0; t < (int)bh; t++)
            {
                float f = t / bh;
                float cx = bx + lean * f * f;
                float w = Mathf.Lerp(w0, 0.4f, f);
                Color c = Color.Lerp(baseCol, tipCol, f);
                c.a = 1f;
                for (int xx = Mathf.FloorToInt(cx - w); xx <= Mathf.CeilToInt(cx + w); xx++)
                    if (xx >= 0 && xx < s && t < s) px[t * s + xx] = c;
            }
            if (plume)   // 芒草穗
            {
                for (int k = 0; k < 90; k++)
                {
                    float fy = bh * Range(0.7f, 1.0f);
                    float ff = fy / bh;
                    int xx = Mathf.RoundToInt(bx + lean * ff * ff + Range(-6f, 6f) * ff);
                    int yy = Mathf.RoundToInt(fy);
                    if (xx >= 0 && xx < s && yy >= 0 && yy < s) px[yy * s + xx] = plumeCol;
                }
            }
        }

        var tex = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = key };
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/" + key + ".asset");
        return tex;
    }

    // ───────────────────────── 水牛、石頭 ─────────────────────────
    static void BuildProps(Terrain terrain)
    {
        var props = new GameObject("Props").transform;
        var hide = Mat("Buffalo_Hide", new Color(0.20f, 0.20f, 0.22f), 0.25f);
        var horn = Mat("Buffalo_Horn", new Color(0.55f, 0.50f, 0.42f), 0.35f);
        var stone = Mat("Boulder", new Color(0.45f, 0.44f, 0.41f), 0.1f);

        int placed = 0, guard = 0;
        while (placed < 7 && guard++ < 500)
        {
            float u = HillUV.x + Range(-0.16f, 0.2f), v = HillUV.y + Range(-0.16f, 0.2f);
            if (PathDist(u, v) < 5f) continue;
            if (Vector2.Distance(new Vector2(u, v), HillUV) < 0.02f) continue;
            if (terrain.terrainData.GetSteepness(u, v) > 18f) continue;
            var pos = UVToWorld(terrain, u, v);
            Buffalo(props, pos, Range(0f, 360f), rng.NextDouble() < 0.7, hide, horn);
            placed++;
        }

        for (int i = 0; i < 30; i++)
        {
            float u = HillUV.x + Range(-0.2f, 0.25f), v = HillUV.y + Range(-0.2f, 0.25f);
            if (PathDist(u, v) < 2.5f) continue;
            var pos = UVToWorld(terrain, u, v);
            var r = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            r.name = "Boulder";
            r.transform.SetParent(props, false);
            float sz = Range(0.4f, 1.6f);
            r.transform.position = pos + Vector3.up * sz * 0.1f;
            r.transform.localScale = new Vector3(sz * Range(1f, 1.6f), sz * Range(0.4f, 0.7f), sz * Range(0.8f, 1.3f));
            r.transform.rotation = Quaternion.Euler(Range(-8f, 8f), Range(0f, 360f), Range(-8f, 8f));
            r.GetComponent<Renderer>().sharedMaterial = stone;
            r.isStatic = true;
        }
    }

    static void Buffalo(Transform parent, Vector3 pos, float yaw, bool grazing, Material hide, Material horn)
    {
        var b = new GameObject("WaterBuffalo").transform;
        b.SetParent(parent, false);
        b.position = pos;
        b.rotation = Quaternion.Euler(0f, yaw, 0f);
        float s = Range(0.9f, 1.1f);
        b.localScale = Vector3.one * s;

        Part(PrimitiveType.Cube, "Body", b, new Vector3(0f, 1.0f, 0f), new Vector3(0.95f, 0.9f, 2.0f), Vector3.zero, hide, true);
        Part(PrimitiveType.Cube, "Hump", b, new Vector3(0f, 1.3f, 0.55f), new Vector3(0.85f, 0.45f, 0.7f), Vector3.zero, hide);
        Part(PrimitiveType.Cube, "Rump", b, new Vector3(0f, 1.15f, -0.75f), new Vector3(0.9f, 0.4f, 0.5f), Vector3.zero, hide);

        Vector3 headPos = grazing ? new Vector3(0f, 0.55f, 1.35f) : new Vector3(0f, 1.05f, 1.3f);
        float headPitch = grazing ? 55f : 15f;
        var head = Part(PrimitiveType.Cube, "Head", b, headPos, new Vector3(0.42f, 0.42f, 0.75f), new Vector3(headPitch, 0f, 0f), hide);
        foreach (int side in new[] { -1, 1 })
        {
            // 牛角：從頭頂往兩側、往後彎
            var hornGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hornGo.name = "Horn";
            UnityEngine.Object.DestroyImmediate(hornGo.GetComponent<Collider>());
            hornGo.transform.SetParent(b, false);
            hornGo.transform.localPosition = headPos + new Vector3(side * 0.34f, 0.2f, grazing ? 0.05f : -0.2f);
            hornGo.transform.localRotation = Quaternion.Euler(-30f, 0f, side * -70f);
            hornGo.transform.localScale = new Vector3(0.07f, 0.3f, 0.07f);
            hornGo.GetComponent<Renderer>().sharedMaterial = horn;
        }
        foreach (float lx in new[] { -0.3f, 0.3f })
            foreach (float lz in new[] { -0.7f, 0.7f })
                Part(PrimitiveType.Cylinder, "Leg", b, new Vector3(lx, 0.36f, lz), new Vector3(0.2f, 0.38f, 0.2f), Vector3.zero, hide);
        Part(PrimitiveType.Cylinder, "Tail", b, new Vector3(0f, 0.85f, -1.05f), new Vector3(0.06f, 0.35f, 0.06f), new Vector3(15f, 0f, 0f), hide);
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 lp, Vector3 ls, Vector3 le, Material m, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp;
        go.transform.localRotation = Quaternion.Euler(le);
        go.transform.localScale = ls;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    // ───────────────────────── 玩家 ─────────────────────────
    static void BuildPlayer(Terrain terrain)
    {
        var player = new GameObject("Player");
        player.transform.position = UVToWorld(terrain, HillUV.x, HillUV.y) + Vector3.up * 0.1f;
        player.transform.rotation = Quaternion.Euler(0f, 45f, 0f);   // 面向步道延伸方向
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
        cam.farClipPlane = 3000f;
        cam.fieldOfView = 65f;
        camGo.AddComponent<AudioListener>();

        var fpc = player.AddComponent<SimpleFirstPersonController>();
        fpc.cameraTransform = camGo.transform;
    }

    // ───────────────────────── 貼圖像素 ─────────────────────────
    static Color GrassPx(int x, int y, int s)
    {
        float n = TileNoise(x, y, s, 0.05f);
        float g = (float)rng.NextDouble() * 0.06f;
        var c = Color.Lerp(new Color(0.34f, 0.42f, 0.18f), new Color(0.52f, 0.58f, 0.28f), n);
        return new Color(c.r + g, c.g + g, c.b + g * 0.5f, 1f);
    }

    static Color DryPx(int x, int y, int s)
    {
        float n = TileNoise(x, y, s, 0.05f);
        float g = (float)rng.NextDouble() * 0.06f;
        var c = Color.Lerp(new Color(0.46f, 0.44f, 0.25f), new Color(0.64f, 0.60f, 0.37f), n);
        return new Color(c.r + g, c.g + g, c.b + g * 0.5f, 1f);
    }

    static Color RockPx(int x, int y, int s)
    {
        float n = TileNoise(x, y, s, 0.04f);
        float g = (float)rng.NextDouble() * 0.08f;
        var c = Color.Lerp(new Color(0.32f, 0.31f, 0.29f), new Color(0.52f, 0.50f, 0.47f), n);
        return new Color(c.r + g, c.g + g, c.b + g, 1f);
    }

    // 石板步道：可無縫重複的 Voronoi 石塊＋長青苔的縫
    static Color StonePx(int x, int y, int s)
    {
        const int g = 4;
        float cell = s / (float)g;
        if (stonePts == null)
        {
            stonePts = new Vector2[g, g];
            for (int i = 0; i < g; i++)
                for (int j = 0; j < g; j++)
                    stonePts[i, j] = new Vector2((i + 0.15f + 0.7f * (float)rng.NextDouble()) * cell,
                                                 (j + 0.15f + 0.7f * (float)rng.NextDouble()) * cell);
        }
        int cx = (int)(x / cell), cy = (int)(y / cell);
        float d1 = float.MaxValue, d2 = float.MaxValue;
        int id = 0;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int ix = cx + dx, iy = cy + dy;
                int wx = ((ix % g) + g) % g, wy = ((iy % g) + g) % g;
                Vector2 p = stonePts[wx, wy] + new Vector2((ix - wx) * cell, (iy - wy) * cell);
                float d = Vector2.Distance(new Vector2(x, y), p);
                if (d < d1) { d2 = d1; d1 = d; id = wx * 7 + wy * 13; }
                else if (d < d2) d2 = d;
            }
        }
        float grain = (float)rng.NextDouble() * 0.05f;
        if (d2 - d1 < 4f) return new Color(0.30f + grain, 0.33f + grain, 0.24f, 1f);
        float shade = 0.5f + (id % 5) * 0.03f + TileNoise(x, y, s, 0.1f) * 0.06f + grain;
        return new Color(shade, shade * 0.98f, shade * 0.93f, 1f);
    }

    // ───────────────────────── 工具 ─────────────────────────
    static Texture2D MakeTex(string key, int size, Func<int, int, int, Color> pixel)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = key };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var c = pixel(x, y, size);
                c.a = 0.05f;   // URP 地形把貼圖 alpha 當光滑度：設低 = 乾爽霧面
                px[y * size + x] = c;
            }
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/" + key + ".asset");
        return tex;
    }

    // 可無縫重複的雜訊（四角混合）
    static float TileNoise(int x, int y, int s, float scale)
    {
        float fx = x / (float)s, fy = y / (float)s;
        float a = Mathf.PerlinNoise(x * scale, y * scale);
        float b = Mathf.PerlinNoise((x + s) * scale, y * scale);
        float c = Mathf.PerlinNoise(x * scale, (y + s) * scale);
        float d = Mathf.PerlinNoise((x + s) * scale, (y + s) * scale);
        return a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + c * (1 - fx) * fy + d * fx * fy;
    }

    static float Fbm(float x, float y, int oct)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int i = 0; i < oct; i++)
        {
            sum += amp * Mathf.PerlinNoise(x * freq, y * freq);
            norm += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        return sum / norm;
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    // 到步道中心線的距離（公尺）
    static float PathDist(float u, float v)
    {
        Vector2 p = new Vector2(u * Size, v * Size);
        float best = float.MaxValue;
        for (int i = 0; i < PathUV.Length - 1; i++)
        {
            Vector2 a = PathUV[i] * Size, b = PathUV[i + 1] * Size;
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            float d = Vector2.Distance(p, a + ab * t);
            if (d < best) best = d;
        }
        return best;
    }

    static Vector3 UVToWorld(Terrain terrain, float u, float v)
    {
        var o = terrain.transform.position;
        var w = new Vector3(o.x + u * Size, 0f, o.z + v * Size);
        w.y = terrain.SampleHeight(w) + o.y;
        return w;
    }

    static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static Shader FindLitShader()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        Shader s = null;
        if (rp != null)
        {
            if (rp.GetType().Name.Contains("HD")) s = Shader.Find("HDRP/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Simple Lit");
        }
        if (s == null) s = Shader.Find("Standard");
        return s;
    }

    static Material CreateTerrainMaterial()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        Shader s;
        if (rp == null) s = Shader.Find("Nature/Terrain/Standard");
        else if (rp.GetType().Name.Contains("HD")) s = Shader.Find("HDRP/TerrainLit");
        else s = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (s == null) return null;
        var m = new Material(s) { name = "M_Terrain" };
        AssetDatabase.CreateAsset(m, Gen + "/M_Terrain.mat");
        return m;
    }

    static Material Mat(string key, Color color, float smooth)
    {
        if (mats.TryGetValue(key, out var cached)) return cached;
        var m = new Material(litShader) { name = key };
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, color);
        foreach (var p in new[] { "_Smoothness", "_Glossiness" })
            if (m.HasProperty(p)) m.SetFloat(p, smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        AssetDatabase.CreateAsset(m, Gen + "/" + key + ".mat");
        mats[key] = m;
        return m;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
