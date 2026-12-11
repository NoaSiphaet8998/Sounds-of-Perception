using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 選單：Tools ▸ Japanese Classroom ▸ Build Scene
/// 生成日式教室（二樓）：木地板、黑板（有粉筆字）、教壇、教卓、30 套學生桌椅、靠窗側大窗＋窗簾、
/// 走廊側拉門、後方置物櫃與後黑板、日光燈、時鐘、映像管電視、喇叭、掃除用具櫃、窗外樹木與對面校舍。
/// 午後陽光從窗戶斜射進來。需要專案裡已有 SimpleFirstPersonController.cs。
/// 重複執行會覆蓋 Assets/JapaneseClassroom/JapaneseClassroom.unity 與 Generated 資料夾內生成的資產。
/// </summary>
public static class JapaneseClassroomBuilder
{
    const string Root = "Assets/JapaneseClassroom";
    const string Gen = Root + "/Generated";
    const string ScenePath = Root + "/JapaneseClassroom.unity";

    // 教室：X 為左右（窗在 -X，走廊在 +X），Z 為前後（黑板在 +Z）
    const float HalfW = 3.5f;   // 寬 7m
    const float HalfD = 4.5f;   // 深 9m
    const float H = 3.0f;       // 天花板高
    const float WallT = 0.2f;
    const float OutsideGround = -4f; // 二樓，窗外地面

    static System.Random rng;
    static Shader litShader;
    static Dictionary<string, Material> mats;

    [MenuItem("Tools/Japanese Classroom/Build Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EnsureFolder(Root);
        EnsureFolder(Gen);
        rng = new System.Random(1204);
        litShader = FindLitShader();
        mats = new Dictionary<string, Material>();

        try
        {
            EditorUtility.DisplayProgressBar("Japanese Classroom", "建立教室…", 0.1f);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();

            var room = new GameObject("Classroom").transform;
            BuildShell(room);
            BuildWindowWall(room);
            BuildCorridorWall(room);
            EditorUtility.DisplayProgressBar("Japanese Classroom", "黑板與教壇…", 0.35f);
            BuildFront(room);
            BuildBack(room);
            BuildCeilingLights(room);
            EditorUtility.DisplayProgressBar("Japanese Classroom", "擺桌椅…", 0.6f);
            BuildDesks(room);
            EditorUtility.DisplayProgressBar("Japanese Classroom", "窗外景色…", 0.8f);
            BuildCorridor();
            BuildOutside();
            BuildPlayer();

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[JapaneseClassroom] 場景完成：" + ScenePath + "（按 Play，WASD 走、滑鼠看）");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // ───────────────────────── 光線 ─────────────────────────
    static void BuildLighting()
    {
        var sunGo = new GameObject("Afternoon Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.88f, 0.72f);
        sun.intensity = 1.5f;
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(24f, 70f, 0f);   // 從窗外(-X)往室內斜射
        RenderSettings.sun = sun;

        try
        {
            var sky = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (sky != null) RenderSettings.skybox = sky;
        }
        catch (Exception) { }
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 0.9f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.006f;
        RenderSettings.fogColor = new Color(0.82f, 0.85f, 0.9f);
    }

    // ───────────────────────── 地板、天花板、前後牆 ─────────────────────────
    static void BuildShell(Transform room)
    {
        var floorTex = MakeTex("T_WoodFloor", 256, FloorPx, true);
        var floor = Mat("WoodFloor", Color.white, 0.45f, floorTex);
        var ceilTex = MakeTex("T_CeilingTile", 256, CeilingPx, true);
        var ceiling = Mat("CeilingTile", Color.white, 0.05f, ceilTex);
        var wall = Mat("Wall_Cream", new Color(0.93f, 0.90f, 0.82f), 0.1f);
        var wains = Mat("Wainscot_Wood", new Color(0.60f, 0.44f, 0.28f), 0.35f);

        var f = FlatQuad("Floor", room, -HalfW, HalfW, -HalfD, HalfD, 0f, true, 1f, floor);
        var fc = f.AddComponent<BoxCollider>();
        fc.center = new Vector3(0f, -0.05f, 0f);
        fc.size = new Vector3(HalfW * 2f, 0.1f, HalfD * 2f);
        FlatQuad("Ceiling", room, -HalfW, HalfW, -HalfD, HalfD, H, false, 0.6f, ceiling);

        // 樓板與屋頂（擋光、外觀用）
        Box("FloorSlab", room, new Vector3(0f, -0.15f, 0f), new Vector3(HalfW * 2f + 2f * WallT, 0.3f, HalfD * 2f + 2f * WallT), wall, true);
        Box("RoofSlab", room, new Vector3(0f, H + 0.15f, 0f), new Vector3(HalfW * 2f + 2f * WallT, 0.3f, HalfD * 2f + 2f * WallT), wall, false);

        // 前牆、後牆
        foreach (int s in new[] { -1, 1 })
        {
            float z = s * (HalfD + WallT / 2f);
            Box(s > 0 ? "FrontWall" : "BackWall", room, new Vector3(0f, H / 2f, z), new Vector3(HalfW * 2f + 2f * WallT, H, WallT), wall, true);
            Box("Wainscot", room, new Vector3(0f, 0.45f, s * (HalfD - 0.01f)), new Vector3(HalfW * 2f, 0.9f, 0.02f), wains);
            Box("Baseboard", room, new Vector3(0f, 0.05f, s * (HalfD - 0.025f)), new Vector3(HalfW * 2f, 0.1f, 0.03f), Mat("Baseboard", new Color(0.35f, 0.25f, 0.17f), 0.3f));
        }
    }

    // ───────────────────────── 窗側（-X）─────────────────────────
    static void BuildWindowWall(Transform room)
    {
        var wall = Mat("Wall_Cream", new Color(0.93f, 0.90f, 0.82f), 0.1f);
        var frame = Mat("Aluminium", new Color(0.78f, 0.79f, 0.80f), 0.6f);
        var glass = GlassMat();
        var sill = Mat("Sill_Wood", new Color(0.70f, 0.55f, 0.36f), 0.4f);
        var curtain = Mat("Curtain", new Color(0.94f, 0.90f, 0.78f), 0.05f);

        float x = -(HalfW + WallT / 2f);
        float winBottom = 0.9f, winTop = 2.6f;
        var w = new GameObject("Window Wall").transform;
        w.SetParent(room, false);

        Box("LowerWall", w, new Vector3(x, winBottom / 2f, 0f), new Vector3(WallT, winBottom, HalfD * 2f + 2f * WallT), wall, true);
        Box("UpperWall", w, new Vector3(x, (winTop + H) / 2f, 0f), new Vector3(WallT, H - winTop, HalfD * 2f + 2f * WallT), wall, true);
        foreach (int s in new[] { -1, 1 })
            Box("EndPillar", w, new Vector3(x, H / 2f, s * (HalfD - 0.25f)), new Vector3(WallT, H, 0.5f + WallT), wall, true);
        Box("MidPillar", w, new Vector3(x, H / 2f, 0f), new Vector3(WallT + 0.06f, H, 0.3f), wall, true);
        Box("Sill", w, new Vector3(-HalfW + 0.08f, winBottom + 0.02f, 0f), new Vector3(0.22f, 0.04f, HalfD * 2f), sill);

        // 兩個窗區，每區 4 扇
        foreach (var sec in new[] { new Vector2(-4.0f, -0.15f), new Vector2(0.15f, 4.0f) })
        {
            float z0 = sec.x, z1 = sec.y, len = z1 - z0;
            int panes = 4;
            float pw = len / panes;
            for (int i = 0; i <= panes; i++)
                Box("Mullion", w, new Vector3(x, (winBottom + winTop) / 2f, z0 + i * pw), new Vector3(0.08f, winTop - winBottom, 0.05f), frame);
            foreach (float y in new[] { winBottom + 0.02f, 2.15f, winTop - 0.02f })
                Box("Rail", w, new Vector3(x, y, (z0 + z1) / 2f), new Vector3(0.08f, 0.05f, len), frame);
            for (int i = 0; i < panes; i++)
            {
                float zc = z0 + (i + 0.5f) * pw;
                // 拉窗前後錯開
                float off = (i % 2 == 0) ? -0.02f : 0.02f;
                var g1 = Box("Glass", w, new Vector3(x + off, (winBottom + 2.15f) / 2f, zc), new Vector3(0.01f, 2.15f - winBottom - 0.05f, pw - 0.04f), glass);
                var g2 = Box("GlassTransom", w, new Vector3(x + off, (2.15f + winTop) / 2f, zc), new Vector3(0.01f, winTop - 2.15f - 0.05f, pw - 0.04f), glass);
                g1.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                g2.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            // 窗簾：收在窗區兩端
            Curtain(w, new Vector3(-HalfW + 0.18f, 0f, z0 + 0.22f), curtain);
            Curtain(w, new Vector3(-HalfW + 0.18f, 0f, z1 - 0.22f), curtain);
        }
        Box("CurtainRail", w, new Vector3(-HalfW + 0.18f, 2.75f, 0f), new Vector3(0.04f, 0.04f, HalfD * 2f - 0.4f), frame);
    }

    static void Curtain(Transform parent, Vector3 basePos, Material m)
    {
        var c = new GameObject("Curtain").transform;
        c.SetParent(parent, false);
        for (int i = 0; i < 6; i++)
        {
            float dz = -0.2f + i * 0.08f;
            float dx = (i % 2 == 0) ? 0.03f : -0.03f;
            Box("Fold", c, new Vector3(basePos.x + dx, 1.8f, basePos.z + dz), new Vector3(0.05f, 1.85f, 0.09f), m);
        }
        Box("Tieback", c, new Vector3(basePos.x, 1.4f, basePos.z), new Vector3(0.14f, 0.05f, 0.5f), m);
    }

    // ───────────────────────── 走廊側（+X）拉門 ─────────────────────────
    static void BuildCorridorWall(Transform room)
    {
        var wall = Mat("Wall_Cream", new Color(0.93f, 0.90f, 0.82f), 0.1f);
        var wains = Mat("Wainscot_Wood", new Color(0.60f, 0.44f, 0.28f), 0.35f);
        var doorMat = Mat("Door_Wood", new Color(0.72f, 0.58f, 0.40f), 0.3f);
        var glass = GlassMat();
        var w = new GameObject("Corridor Wall").transform;
        w.SetParent(room, false);

        float x = HalfW + WallT / 2f;
        float doorH = 1.9f;
        // 門洞：後門 z[-4.0,-3.05]、前門 z[3.05,4.0]
        Box("Wall_Back", w, new Vector3(x, H / 2f, -(HalfD + 4.0f + WallT) / 2f), new Vector3(WallT, H, HalfD - 4.0f + WallT), wall, true);
        Box("Wall_Mid", w, new Vector3(x, H / 2f, 0f), new Vector3(WallT, H, 6.1f), wall, true);
        Box("Wall_Front", w, new Vector3(x, H / 2f, (HalfD + 4.0f + WallT) / 2f), new Vector3(WallT, H, HalfD - 4.0f + WallT), wall, true);
        foreach (int s in new[] { -1, 1 })
            Box("DoorHeader", w, new Vector3(x, (doorH + H) / 2f, s * 3.525f), new Vector3(WallT, H - doorH, 0.95f), wall, true);
        Box("Wainscot", w, new Vector3(HalfW - 0.01f, 0.45f, 0f), new Vector3(0.02f, 0.9f, 6.1f), wains);

        // 拉門：後門半開、前門關著
        foreach (int s in new[] { -1, 1 })
        {
            float zc = s * 3.525f + (s < 0 ? 0.55f : 0f);
            var d = new GameObject("SlidingDoor").transform;
            d.SetParent(w, false);
            Box("Panel_Low", d, new Vector3(HalfW + WallT + 0.03f, 0.55f, zc), new Vector3(0.04f, 1.1f, 0.95f), doorMat, true);
            Box("Panel_Top", d, new Vector3(HalfW + WallT + 0.03f, 1.82f, zc), new Vector3(0.04f, 0.16f, 0.95f), doorMat, true);
            Box("Panel_Side1", d, new Vector3(HalfW + WallT + 0.03f, 1.42f, zc - 0.42f), new Vector3(0.04f, 0.64f, 0.11f), doorMat, true);
            Box("Panel_Side2", d, new Vector3(HalfW + WallT + 0.03f, 1.42f, zc + 0.42f), new Vector3(0.04f, 0.64f, 0.11f), doorMat, true);
            var g = Box("DoorGlass", d, new Vector3(HalfW + WallT + 0.03f, 1.42f, zc), new Vector3(0.01f, 0.64f, 0.73f), glass);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("Handle", d, new Vector3(HalfW + WallT, 1.0f, zc + 0.38f), new Vector3(0.02f, 0.12f, 0.04f), Mat("Metal_Tube", new Color(0.55f, 0.57f, 0.58f), 0.6f));
        }
        // 走廊側上方的小窗（欄間）
        var frame = Mat("Aluminium", new Color(0.78f, 0.79f, 0.80f), 0.6f);
        Box("TransomFrame", w, new Vector3(HalfW - 0.02f, 2.55f, 0f), new Vector3(0.04f, 0.5f, 5.6f), frame);
        var tg = Box("TransomGlass", w, new Vector3(HalfW - 0.04f, 2.55f, 0f), new Vector3(0.01f, 0.42f, 5.5f), Mat("Frosted", new Color(0.85f, 0.88f, 0.9f), 0.7f));
        tg.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // ───────────────────────── 前方：黑板、教壇、教卓 ─────────────────────────
    static void BuildFront(Transform room)
    {
        var f = new GameObject("Front").transform;
        f.SetParent(room, false);
        var wood = Mat("Platform_Wood", new Color(0.55f, 0.40f, 0.25f), 0.4f);
        var frame = Mat("Aluminium", new Color(0.78f, 0.79f, 0.80f), 0.6f);
        var boardTex = MakeChalkboardTex();
        var board = Mat("Chalkboard", Color.white, 0.08f, boardTex);
        var cork = Mat("Cork", new Color(0.72f, 0.56f, 0.36f), 0.05f);
        var paper = Mat("Paper", new Color(0.97f, 0.97f, 0.95f), 0.05f);
        var black = Mat("Plastic_Black", new Color(0.08f, 0.08f, 0.09f), 0.5f);
        var white = Mat("Plastic_White", new Color(0.95f, 0.95f, 0.93f), 0.4f);
        float zf = HalfD;

        // 教壇
        Box("Platform", f, new Vector3(0f, 0.1f, zf - 0.6f), new Vector3(6.0f, 0.2f, 1.2f), wood, true);
        // 黑板
        Box("BoardFrame", f, new Vector3(0f, 1.55f, zf - 0.02f), new Vector3(5.0f, 1.35f, 0.03f), frame);
        Box("Chalkboard", f, new Vector3(0f, 1.55f, zf - 0.04f), new Vector3(4.8f, 1.2f, 0.02f), board);
        Box("ChalkTray", f, new Vector3(0f, 0.9f, zf - 0.08f), new Vector3(4.8f, 0.03f, 0.1f), frame);
        Color[] chalkCols = { Color.white, new Color(1f, 0.9f, 0.3f), new Color(1f, 0.45f, 0.45f), Color.white };
        for (int i = 0; i < 4; i++)
            CylX("Chalk", f, new Vector3(-1.6f + i * 0.12f, 0.925f, zf - 0.09f), 0.006f, 0.08f, Mat("Chalk_" + i, chalkCols[i], 0.05f));
        Box("Eraser", f, new Vector3(1.2f, 0.935f, zf - 0.09f), new Vector3(0.13f, 0.04f, 0.05f), Mat("Eraser", new Color(0.25f, 0.25f, 0.6f), 0.1f));
        // 黑板兩側的布告欄
        foreach (int s in new[] { -1, 1 })
        {
            Box("Corkboard", f, new Vector3(s * 3.0f, 1.55f, zf - 0.02f), new Vector3(0.8f, 1.2f, 0.02f), cork);
            for (int i = 0; i < 3; i++)
                Box("Notice", f, new Vector3(s * 3.0f + Range(-0.2f, 0.2f), 1.25f + i * 0.33f, zf - 0.035f), new Vector3(0.21f, 0.29f, 0.005f), paper);
        }
        // 時鐘
        var clockPos = new Vector3(0f, 2.55f, zf - 0.03f);
        CylZ("ClockRim", f, clockPos, 0.19f, 0.05f, black);
        CylZ("ClockFace", f, clockPos + new Vector3(0f, 0f, -0.03f), 0.17f, 0.01f, white);
        var hour = Box("HourHand", f, clockPos + new Vector3(0.03f, 0.03f, -0.04f), new Vector3(0.012f, 0.09f, 0.005f), black);
        hour.transform.rotation = Quaternion.Euler(0f, 0f, -45f);   // 約 1 點半
        var minute = Box("MinuteHand", f, clockPos + new Vector3(0f, -0.06f, -0.045f), new Vector3(0.008f, 0.13f, 0.005f), black);
        minute.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
        // 映像管電視（掛在前方窗側角落）
        Box("TV_Bracket", f, new Vector3(-2.9f, 2.62f, zf - 0.25f), new Vector3(0.08f, 0.04f, 0.5f), frame);
        Box("TV_Body", f, new Vector3(-2.9f, 2.38f, zf - 0.4f), new Vector3(0.55f, 0.45f, 0.45f), Mat("TV_Shell", new Color(0.2f, 0.2f, 0.21f), 0.4f));
        Box("TV_Screen", f, new Vector3(-2.9f, 2.38f, zf - 0.63f), new Vector3(0.45f, 0.35f, 0.01f), Mat("TV_Screen", new Color(0.05f, 0.07f, 0.08f), 0.9f));
        // 廣播喇叭
        Box("Speaker", f, new Vector3(2.9f, 2.65f, zf - 0.1f), new Vector3(0.4f, 0.3f, 0.18f), Mat("Speaker", new Color(0.88f, 0.85f, 0.76f), 0.2f));
        // 教卓
        var desk = new GameObject("TeacherDesk").transform;
        desk.SetParent(f, false);
        Box("Body", desk, new Vector3(0f, 0.2f + 0.48f, zf - 0.85f), new Vector3(1.1f, 0.96f, 0.55f), wood, true);
        Box("Top", desk, new Vector3(0f, 0.2f + 0.975f, zf - 0.85f), new Vector3(1.2f, 0.03f, 0.6f), Mat("DeskTop_Light", new Color(0.78f, 0.64f, 0.44f), 0.45f));
        Box("Roster", desk, new Vector3(-0.25f, 1.2f, zf - 0.85f), new Vector3(0.24f, 0.02f, 0.32f), Mat("Roster_Blue", new Color(0.15f, 0.25f, 0.5f), 0.3f));
        Box("ChalkBox", desk, new Vector3(0.3f, 1.22f, zf - 0.8f), new Vector3(0.15f, 0.06f, 0.1f), white);
    }

    // ───────────────────────── 後方：置物櫃、後黑板 ─────────────────────────
    static void BuildBack(Transform room)
    {
        var b = new GameObject("Back").transform;
        b.SetParent(room, false);
        var locker = Mat("Locker_Wood", new Color(0.74f, 0.60f, 0.42f), 0.35f);
        var green = Mat("BackBoard", new Color(0.14f, 0.30f, 0.22f), 0.08f);
        var frame = Mat("Aluminium", new Color(0.78f, 0.79f, 0.80f), 0.6f);
        var paper = Mat("Paper", new Color(0.97f, 0.97f, 0.95f), 0.05f);
        var steel = Mat("Steel_Gray", new Color(0.62f, 0.64f, 0.66f), 0.45f);
        Color[] bagCols = { new Color(0.1f, 0.12f, 0.25f), new Color(0.08f, 0.08f, 0.08f), new Color(0.55f, 0.1f, 0.1f), new Color(0.35f, 0.3f, 0.25f) };

        float zb = -HalfD;
        float w = 6.6f, h = 0.95f, d = 0.42f;
        float zc = zb + d / 2f;
        var lk = new GameObject("Lockers").transform;
        lk.SetParent(b, false);
        Box("Back", lk, new Vector3(0f, h / 2f, zb + 0.01f), new Vector3(w, h, 0.02f), locker);
        foreach (float y in new[] { 0.02f, 0.33f, 0.64f, h - 0.01f })
            Box("Shelf", lk, new Vector3(0f, y, zc), new Vector3(w, 0.02f, d), locker);
        int cols = 18;
        float cw = w / cols;
        for (int i = 0; i <= cols; i++)
            Box("Divider", lk, new Vector3(-w / 2f + i * cw, h / 2f, zc), new Vector3(0.02f, h, d), locker);
        var col = lk.gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, h / 2f, zc);
        col.size = new Vector3(w, h, d);
        // 書包
        for (int i = 0; i < cols; i++)
        {
            for (int r = 0; r < 3; r++)
            {
                if (rng.NextDouble() > 0.45) continue;
                float y0 = new[] { 0.03f, 0.34f, 0.65f }[r];
                int bc = rng.Next(bagCols.Length);
                Box("Bag", lk, new Vector3(-w / 2f + (i + 0.5f) * cw + Range(-0.02f, 0.02f), y0 + 0.12f, zc + Range(-0.03f, 0.05f)),
                    new Vector3(cw - 0.07f, 0.22f + Range(0f, 0.04f), 0.3f), Mat("Bag_" + bc, bagCols[bc], 0.35f));
            }
        }
        // 後黑板與公告
        Box("BackBoardFrame", b, new Vector3(0f, 1.7f, zb + 0.015f), new Vector3(5.4f, 1.2f, 0.03f), frame);
        Box("BackBoard", b, new Vector3(0f, 1.7f, zb + 0.03f), new Vector3(5.2f, 1.05f, 0.02f), green);
        for (int i = 0; i < 9; i++)
        {
            var p = Box("Notice", b, new Vector3(-2.3f + i * 0.55f + Range(-0.05f, 0.05f), 1.7f + Range(-0.25f, 0.25f), zb + 0.045f),
                new Vector3(0.21f, 0.29f, 0.004f), i == 4 ? Mat("Paper_Pink", new Color(0.98f, 0.8f, 0.85f), 0.05f) : paper);
            p.transform.rotation = Quaternion.Euler(0f, 0f, Range(-4f, 4f));
        }
        // 掃除用具櫃
        Box("CleaningLocker", b, new Vector3(HalfW - 0.3f, 0.9f, -2.5f), new Vector3(0.5f, 1.8f, 0.45f), steel, true);
        Box("CleaningLockerVent", b, new Vector3(HalfW - 0.56f, 1.5f, -2.5f), new Vector3(0.01f, 0.15f, 0.3f), Mat("Steel_Dark", new Color(0.35f, 0.36f, 0.38f), 0.4f));
    }

    // ───────────────────────── 日光燈 ─────────────────────────
    static void BuildCeilingLights(Transform room)
    {
        var l = new GameObject("Ceiling Lights").transform;
        l.SetParent(room, false);
        var housing = Mat("Fixture_White", new Color(0.95f, 0.95f, 0.95f), 0.4f);
        var tube = Mat("Fluorescent", new Color(1f, 1f, 1f), 0.5f, null, new Color(0.95f, 0.98f, 1f) * 1.5f);
        foreach (float x in new[] { -1.9f, 0f, 1.9f })
        {
            foreach (float z in new[] { -2.6f, 0f, 2.6f })
            {
                Box("Fixture", l, new Vector3(x, H - 0.04f, z), new Vector3(0.22f, 0.06f, 1.3f), housing);
                foreach (float dx in new[] { -0.05f, 0.05f })
                    CylZ("Tube", l, new Vector3(x + dx, H - 0.09f, z), 0.016f, 1.22f, tube);
            }
            var lg = new GameObject("FillLight");
            lg.transform.SetParent(l, false);
            lg.transform.position = new Vector3(x, H - 0.3f, 0f);
            var pl = lg.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.range = 7f;
            pl.intensity = 0.5f;
            pl.color = new Color(0.95f, 0.97f, 1f);
            pl.shadows = LightShadows.None;
        }
    }

    // ───────────────────────── 學生桌椅 ─────────────────────────
    static void BuildDesks(Transform room)
    {
        var all = new GameObject("Student Desks").transform;
        all.SetParent(room, false);
        var top = Mat("DeskTop_Light", new Color(0.78f, 0.64f, 0.44f), 0.45f);
        var tubeM = Mat("Metal_Tube", new Color(0.55f, 0.57f, 0.58f), 0.6f);
        var shelf = Mat("Steel_Gray", new Color(0.62f, 0.64f, 0.66f), 0.45f);
        var seat = Mat("Chair_Wood", new Color(0.70f, 0.55f, 0.36f), 0.4f);

        float[] xs = { -2.7f, -1.62f, -0.54f, 0.54f, 1.62f, 2.7f };
        float[] zs = { 2.2f, 1.15f, 0.1f, -0.95f, -2.0f };
        foreach (float z in zs)
        {
            foreach (float x in xs)
            {
                float jx = Range(-0.03f, 0.03f), jz = Range(-0.04f, 0.04f);
                Desk(all, new Vector3(x + jx, 0f, z + jz), Range(-3f, 3f), top, tubeM, shelf);
                bool pushed = rng.NextDouble() < 0.3;
                float cz = z - (pushed ? 0.62f : 0.42f) + jz;
                Chair(all, new Vector3(x + jx + Range(-0.04f, 0.04f), 0f, cz), Range(-8f, 8f) + (pushed ? Range(-15f, 15f) : 0f), seat, tubeM);
            }
        }
    }

    static void Desk(Transform parent, Vector3 pos, float yaw, Material top, Material tube, Material shelf)
    {
        var d = new GameObject("Desk").transform;
        d.SetParent(parent, false);
        d.position = pos;
        d.rotation = Quaternion.Euler(0f, yaw, 0f);
        LBox("Top", d, new Vector3(0f, 0.71f, 0f), new Vector3(0.6f, 0.025f, 0.45f), top);
        LBox("BookShelf", d, new Vector3(0f, 0.6f, 0.02f), new Vector3(0.54f, 0.13f, 0.38f), shelf);
        foreach (float lx in new[] { -0.27f, 0.27f })
            foreach (float lz in new[] { -0.19f, 0.19f })
                LCyl("Leg", d, new Vector3(lx, 0.35f, lz), 0.013f, 0.7f, tube);
        foreach (float lx in new[] { -0.27f, 0.27f })
            LBox("FootBar", d, new Vector3(lx, 0.08f, 0f), new Vector3(0.02f, 0.02f, 0.38f), tube);
        LBox("BagHook", d, new Vector3(0.31f, 0.62f, 0f), new Vector3(0.03f, 0.04f, 0.02f), tube);
        var c = d.gameObject.AddComponent<BoxCollider>();
        c.center = new Vector3(0f, 0.36f, 0f);
        c.size = new Vector3(0.6f, 0.72f, 0.45f);
    }

    static void Chair(Transform parent, Vector3 pos, float yaw, Material seat, Material tube)
    {
        var c = new GameObject("Chair").transform;
        c.SetParent(parent, false);
        c.position = pos;
        c.rotation = Quaternion.Euler(0f, yaw, 0f);
        LBox("Seat", c, new Vector3(0f, 0.42f, 0f), new Vector3(0.38f, 0.02f, 0.36f), seat);
        LBox("Backrest", c, new Vector3(0f, 0.74f, -0.17f), new Vector3(0.38f, 0.18f, 0.015f), seat);
        foreach (float lx in new[] { -0.17f, 0.17f })
        {
            LCyl("FrontLeg", c, new Vector3(lx, 0.21f, 0.15f), 0.011f, 0.42f, tube);
            LCyl("BackPost", c, new Vector3(lx, 0.42f, -0.16f), 0.011f, 0.84f, tube);
        }
        var col = c.gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.42f, 0f);
        col.size = new Vector3(0.38f, 0.84f, 0.36f);
    }

    // ───────────────────────── 走廊、窗外 ─────────────────────────
    static void BuildCorridor()
    {
        var c = new GameObject("Corridor").transform;
        var floor = Mat("WoodFloor", Color.white, 0.45f);
        var wall = Mat("Wall_Cream", new Color(0.93f, 0.90f, 0.82f), 0.1f);
        var ceiling = Mat("CeilingTile", Color.white, 0.05f);
        float x0 = HalfW + WallT, x1 = x0 + 2.4f;
        var f = FlatQuad("CorridorFloor", c, x0, x1, -8f, 8f, 0f, true, 1f, floor);
        var fc = f.AddComponent<BoxCollider>();
        fc.center = new Vector3((x0 + x1) / 2f, -0.05f, 0f);
        fc.size = new Vector3(x1 - x0, 0.1f, 16f);
        FlatQuad("CorridorCeiling", c, x0, x1, -8f, 8f, H, false, 0.6f, ceiling);
        Box("OuterWall_Low", c, new Vector3(x1 + 0.1f, 0.5f, 0f), new Vector3(0.2f, 1.0f, 16f), wall, true);
        Box("OuterWall_High", c, new Vector3(x1 + 0.1f, 2.8f, 0f), new Vector3(0.2f, 0.4f, 16f), wall, true);
        for (int i = 0; i <= 8; i++)
            Box("OuterPillar", c, new Vector3(x1 + 0.1f, 1.8f, -8f + i * 2f), new Vector3(0.2f, 1.6f, 0.15f), wall, true);
        foreach (int s in new[] { -1, 1 })
            Box("CorridorEnd", c, new Vector3((x0 + x1) / 2f, H / 2f, s * 8f), new Vector3(x1 - x0 + 0.4f, H, 0.2f), wall, true);
        Box("CorridorSlab", c, new Vector3((x0 + x1) / 2f + 0.1f, H + 0.15f, 0f), new Vector3(x1 - x0 + 0.4f, 0.3f, 16.4f), wall);
        Box("CorridorFloorSlab", c, new Vector3((x0 + x1) / 2f + 0.1f, -0.15f, 0f), new Vector3(x1 - x0 + 0.4f, 0.3f, 16.4f), wall);
    }

    static void BuildOutside()
    {
        var o = new GameObject("Outside").transform;
        var ground = Mat("Schoolyard", new Color(0.62f, 0.55f, 0.42f), 0.05f);
        var grass = Mat("OutsideGrass", new Color(0.35f, 0.48f, 0.25f), 0.05f);
        var bark = Mat("Bark", new Color(0.32f, 0.24f, 0.17f), 0.05f);
        Color[] leafCols = { new Color(0.25f, 0.45f, 0.2f), new Color(0.32f, 0.52f, 0.24f), new Color(0.55f, 0.62f, 0.25f) };
        var bldg = Mat("Building_Concrete", new Color(0.86f, 0.85f, 0.82f), 0.1f);
        var winStrip = Mat("Building_Windows", new Color(0.3f, 0.38f, 0.45f), 0.8f);

        Box("Ground", o, new Vector3(0f, OutsideGround - 0.2f, 0f), new Vector3(200f, 0.4f, 200f), ground, true);
        Box("GrassStrip", o, new Vector3(-7f, OutsideGround + 0.01f, 0f), new Vector3(4f, 0.02f, 60f), grass);
        // 教室這棟的一樓外牆（讓窗外往下看不會空掉）
        Box("LowerStorey", o, new Vector3(0f, OutsideGround / 2f - 0.15f, 0f), new Vector3(HalfW * 2f + 0.4f, -OutsideGround - 0.3f, HalfD * 2f + 0.4f), bldg, true);
        Box("CorridorLowerStorey", o, new Vector3(HalfW + 1.5f, OutsideGround / 2f - 0.15f, 0f), new Vector3(2.8f, -OutsideGround - 0.3f, 16.4f), bldg, true);

        // 行道樹（樹冠剛好在窗戶高度）
        for (int i = 0; i < 14; i++)
        {
            float x = -6f - Range(0f, 22f);
            float z = Range(-25f, 25f);
            float th = Range(5f, 7.5f);
            var t = new GameObject("Tree").transform;
            t.SetParent(o, false);
            CylY("Trunk", t, new Vector3(x, OutsideGround + th / 2f, z), Range(0.15f, 0.25f), th, bark);
            int lc = rng.Next(leafCols.Length);
            for (int k = 0; k < 4; k++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s.name = "Canopy";
                UnityEngine.Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(t, false);
                s.transform.position = new Vector3(x + Range(-1f, 1f), OutsideGround + th + Range(-0.5f, 1.2f), z + Range(-1f, 1f));
                s.transform.localScale = Vector3.one * Range(2.2f, 3.6f);
                s.GetComponent<Renderer>().sharedMaterial = Mat("Leaves_" + lc, leafCols[lc], 0.1f);
            }
        }
        // 對面校舍
        float bx = -42f;
        Box("OppositeBuilding", o, new Vector3(bx, OutsideGround + 7f, 0f), new Vector3(10f, 14f, 70f), bldg, true);
        for (int fl = 0; fl < 4; fl++)
            Box("WindowStrip", o, new Vector3(bx + 5.02f, OutsideGround + 1.8f + fl * 3.3f, 0f), new Vector3(0.05f, 1.5f, 66f), winStrip);
        Box("RoofEdge", o, new Vector3(bx, OutsideGround + 14.2f, 0f), new Vector3(10.4f, 0.4f, 70.4f), Mat("Building_Trim", new Color(0.7f, 0.68f, 0.64f), 0.1f));
    }

    // ───────────────────────── 玩家 ─────────────────────────
    static void BuildPlayer()
    {
        var player = new GameObject("Player");
        player.transform.position = new Vector3(0f, 0.02f, -3.4f);   // 教室後方，面向黑板
        player.transform.rotation = Quaternion.identity;
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.7f;
        cc.radius = 0.2f;    // 桌間走道窄，半徑調小
        cc.center = new Vector3(0f, 0.85f, 0f);
        cc.stepOffset = 0.25f;
        cc.slopeLimit = 45f;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 500f;
        cam.fieldOfView = 70f;
        camGo.AddComponent<AudioListener>();

        var fpc = player.AddComponent<SimpleFirstPersonController>();
        fpc.cameraTransform = camGo.transform;
        fpc.walkSpeed = 1.4f;
        fpc.runSpeed = 3.5f;
    }

    // ───────────────────────── 貼圖 ─────────────────────────
    static float[] plankJoint;
    static float[] plankTint;

    // 木地板：256px = 1m，8 條 12.5cm 地板條沿 Z 方向，接縫錯開
    static Color FloorPx(int x, int y, int s)
    {
        const int planks = 8;
        int pw = s / planks;
        if (plankJoint == null)
        {
            plankJoint = new float[planks];
            plankTint = new float[planks];
            for (int i = 0; i < planks; i++) { plankJoint[i] = (float)rng.NextDouble() * s; plankTint[i] = (float)rng.NextDouble(); }
        }
        int p = x / pw;
        int lx = x % pw;
        if (lx == 0) return new Color(0.22f, 0.15f, 0.09f, 1f);
        if (Mathf.Abs(y - plankJoint[p]) < 1f) return new Color(0.25f, 0.17f, 0.1f, 1f);
        float t = y / (float)s;
        float a = Mathf.PerlinNoise(lx * 0.12f + p * 13f, y * 0.02f);
        float b = Mathf.PerlinNoise(lx * 0.12f + p * 13f, (y - s) * 0.02f);
        float grain = Mathf.Lerp(a, b, t);
        float fine = Mathf.Lerp(Mathf.PerlinNoise(lx * 0.6f + p * 7f, y * 0.1f), Mathf.PerlinNoise(lx * 0.6f + p * 7f, (y - s) * 0.1f), t);
        var c = Color.Lerp(new Color(0.55f, 0.37f, 0.21f), new Color(0.72f, 0.52f, 0.31f), plankTint[p]);
        float k = 0.82f + 0.25f * grain + 0.08f * fine;
        return new Color(c.r * k, c.g * k, c.b * k, 1f);
    }

    // 天花板吸音板：256px = 60cm 一塊
    static Color CeilingPx(int x, int y, int s)
    {
        if (x < 2 || y < 2) return new Color(0.72f, 0.72f, 0.7f, 1f);
        float v = 0.9f + (float)rng.NextDouble() * 0.04f;
        if (rng.NextDouble() < 0.012) v = 0.62f;   // 吸音孔
        return new Color(v, v, v * 0.98f, 1f);
    }

    // 黑板：底色、擦拭痕、粉筆字（像手寫的波浪線）
    static Texture2D MakeChalkboardTex()
    {
        int w = 1024, h = 256;
        var px = new Color[w * h];
        var baseCol = new Color(0.13f, 0.29f, 0.21f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float smudge = Mathf.PerlinNoise(x * 0.008f, y * 0.03f) * 0.06f + Mathf.PerlinNoise(x * 0.05f + 9f, y * 0.004f) * 0.03f;
                px[y * w + x] = new Color(baseCol.r + smudge, baseCol.g + smudge, baseCol.b + smudge, 1f);
            }
        var chalk = new Color(0.9f, 0.92f, 0.88f, 1f);
        var yellow = new Color(0.95f, 0.88f, 0.45f, 1f);
        // 左側三分之二：五行「字」
        for (int row = 0; row < 5; row++)
        {
            float baseY = h - 40 - row * 40;
            float x = 40 + Range(0f, 30f);
            float end = 640 - Range(0f, 200f);
            var col = row == 0 ? yellow : chalk;
            while (x < end)
            {
                float wordLen = Range(25f, 60f);
                float phase = Range(0f, 6f);
                for (float t = 0; t < wordLen; t += 0.5f)
                {
                    float yy = baseY + Mathf.Sin((t + phase) * 0.9f) * 7f + Mathf.Sin(t * 0.37f) * 3f;
                    Dot(px, w, h, x + t, yy, 1.3f, col);
                }
                x += wordLen + Range(10f, 22f);
            }
        }
        // 右側：一個圓與箭頭（像上課畫的圖）
        for (float a = 0; a < Mathf.PI * 2f; a += 0.01f)
            Dot(px, w, h, 800 + Mathf.Cos(a) * 55f, 150 + Mathf.Sin(a) * 55f, 1.5f, chalk);
        for (float t = 0; t < 90; t += 0.5f) Dot(px, w, h, 870 + t, 150 - t * 0.4f, 1.4f, chalk);
        // 最右側直書的日期欄
        for (int i = 0; i < 4; i++)
            for (float t = 0; t < 22; t += 0.5f)
                Dot(px, w, h, 990 + Mathf.Sin(t + i) * 5f, 220 - i * 32 - t, 1.3f, chalk);

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "T_Chalkboard" };
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/T_Chalkboard.asset");
        return tex;
    }

    static void Dot(Color[] px, int w, int h, float cx, float cy, float r, Color c)
    {
        for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
            for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                px[y * w + x] = Color.Lerp(px[y * w + x], c, 0.8f);
            }
    }

    static Texture2D MakeTex(string key, int size, Func<int, int, int, Color> pixel, bool repeat)
    {
        plankJoint = null;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = key };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = pixel(x, y, size);
        tex.SetPixels(px);
        tex.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 8;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/" + key + ".asset");
        return tex;
    }

    // ───────────────────────── 幾何工具 ─────────────────────────
    static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material m, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = true;
        return go;
    }

    static GameObject Cyl(string name, Transform parent, Vector3 center, Quaternion rot, float r, float len, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.rotation = rot;
        go.transform.localScale = new Vector3(r * 2f, len / 2f, r * 2f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        go.isStatic = true;
        return go;
    }
    static GameObject CylY(string n, Transform p, Vector3 c, float r, float len, Material m) => Cyl(n, p, c, Quaternion.identity, r, len, m);
    static GameObject CylZ(string n, Transform p, Vector3 c, float r, float len, Material m) => Cyl(n, p, c, Quaternion.Euler(90f, 0f, 0f), r, len, m);
    static GameObject CylX(string n, Transform p, Vector3 c, float r, float len, Material m) => Cyl(n, p, c, Quaternion.Euler(0f, 0f, 90f), r, len, m);

    // 以父物件為基準的局部方塊／圓柱（桌椅用）
    static GameObject LBox(string name, Transform parent, Vector3 lp, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        go.isStatic = true;
        return go;
    }

    static GameObject LCyl(string name, Transform parent, Vector3 lp, float r, float len, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp;
        go.transform.localScale = new Vector3(r * 2f, len / 2f, r * 2f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        go.isStatic = true;
        return go;
    }

    // 平面（UV 依世界座標，貼圖比例正確）
    static GameObject FlatQuad(string name, Transform parent, float x0, float x1, float z0, float z1, float y, bool up, float uvScale, Material m)
    {
        var mesh = new Mesh { name = name + "_Mesh" };
        mesh.vertices = new[] { new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1) };
        mesh.uv = new[] { new Vector2(x0, z0) / uvScale, new Vector2(x1, z0) / uvScale, new Vector2(x1, z1) / uvScale, new Vector2(x0, z1) / uvScale };
        mesh.triangles = up ? new[] { 0, 3, 2, 0, 2, 1 } : new[] { 0, 2, 3, 0, 1, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, Gen + "/" + name + "_Mesh.asset");

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        go.isStatic = true;
        return go;
    }

    // ───────────────────────── 材質 ─────────────────────────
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

    static Material Mat(string key, Color color, float smooth, Texture2D tex = null, Color? emission = null)
    {
        if (mats.TryGetValue(key, out var cached)) return cached;
        var m = new Material(litShader) { name = key };
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, color);
        if (tex != null)
            foreach (var p in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" })
                if (m.HasProperty(p)) m.SetTexture(p, tex);
        foreach (var p in new[] { "_Smoothness", "_Glossiness" })
            if (m.HasProperty(p)) m.SetFloat(p, smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(m, Gen + "/" + key + ".mat");
        mats[key] = m;
        return m;
    }

    // 半透明玻璃（URP 與 Built-in 都設定）
    static Material GlassMat()
    {
        if (mats.TryGetValue("Glass", out var cached)) return cached;
        var m = new Material(litShader) { name = "Glass" };
        var c = new Color(0.75f, 0.85f, 0.9f, 0.12f);
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, c);
        foreach (var p in new[] { "_Smoothness", "_Glossiness" })
            if (m.HasProperty(p)) m.SetFloat(p, 0.95f);
        if (m.HasProperty("_Surface"))   // URP
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        if (m.HasProperty("_Mode"))      // Built-in Standard
        {
            m.SetFloat("_Mode", 3f);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        }
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, Gen + "/Glass.mat");
        mats["Glass"] = m;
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
