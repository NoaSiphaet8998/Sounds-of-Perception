using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 選單：Tools ▸ White Start Scene ▸ Build Scene
/// 生成全白的初始場景：一間白色房間，牆角與交界處有柔和的陰影（烘在貼圖裡），看得出空間形狀。
/// 第一人稱，用導盲杖（滑鼠左鍵或 E）輕敲地面，敲到的地方會亮起黃光並發出聲音；畫面上方有提示文字。
/// 並把這個場景設為 Build Settings 的第一個場景，其餘已生成的場景依序接在後面。
/// 需要專案裡已有 SimpleFirstPersonController.cs。
/// </summary>
public static class WhiteStartSceneBuilder
{
    const string Root = "Assets/WhiteStart";
    const string Gen = Root + "/Generated";
    const string ScenePath = Root + "/WhiteStart.unity";

    // 房間尺寸（公尺）
    const float W = 6f;    // 寬
    const float Ht = 3f;   // 高
    const float D = 12f;   // 深

    static readonly string[] OtherScenes =
    {
        "Assets/SidewalkScene/Sidewalk.unity",
        "Assets/GrasslandScene/Grassland.unity",
        "Assets/JapaneseClassroom/JapaneseClassroom.unity",
    };

    [MenuItem("Tools/White Start Scene/Build Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EnsureFolder(Root);
        EnsureFolder(Gen);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;

        // ── 房間六個面（貼圖內含牆角陰影，用 Unlit 呈現，跟參考圖一樣乾淨）
        float hx = W / 2f, hz = D / 2f;
        var room = new GameObject("White Room").transform;
        Face(room, "Floor", new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), Vector3.up, W, D, 1.0f);
        Face(room, "Ceiling", new Vector3(-hx, Ht, -hz), new Vector3(hx, Ht, -hz), new Vector3(hx, Ht, hz), new Vector3(-hx, Ht, hz), Vector3.down, W, D, 0.96f);
        Face(room, "Wall_Left", new Vector3(-hx, 0, -hz), new Vector3(-hx, 0, hz), new Vector3(-hx, Ht, hz), new Vector3(-hx, Ht, -hz), Vector3.right, D, Ht, 0.98f);
        Face(room, "Wall_Right", new Vector3(hx, 0, hz), new Vector3(hx, 0, -hz), new Vector3(hx, Ht, -hz), new Vector3(hx, Ht, hz), Vector3.left, D, Ht, 0.98f);
        Face(room, "Wall_Front", new Vector3(-hx, 0, hz), new Vector3(hx, 0, hz), new Vector3(hx, Ht, hz), new Vector3(-hx, Ht, hz), Vector3.back, W, Ht, 0.93f);
        Face(room, "Wall_Back", new Vector3(hx, 0, -hz), new Vector3(-hx, 0, -hz), new Vector3(-hx, Ht, -hz), new Vector3(hx, Ht, -hz), Vector3.forward, W, Ht, 0.98f);

        // 碰撞（看不見）
        var cols = new GameObject("Colliders").transform;
        cols.SetParent(room, false);
        AddCollider(cols, "Floor", new Vector3(0, -0.1f, 0), new Vector3(W + 0.4f, 0.2f, D + 0.4f));
        AddCollider(cols, "Ceiling", new Vector3(0, Ht + 0.1f, 0), new Vector3(W + 0.4f, 0.2f, D + 0.4f));
        AddCollider(cols, "Left", new Vector3(-hx - 0.1f, Ht / 2f, 0), new Vector3(0.2f, Ht, D + 0.4f));
        AddCollider(cols, "Right", new Vector3(hx + 0.1f, Ht / 2f, 0), new Vector3(0.2f, Ht, D + 0.4f));
        AddCollider(cols, "Front", new Vector3(0, Ht / 2f, hz + 0.1f), new Vector3(W + 0.4f, Ht, 0.2f));
        AddCollider(cols, "Back", new Vector3(0, Ht / 2f, -hz - 0.1f), new Vector3(W + 0.4f, Ht, 0.2f));

        // ── 玩家（房間後段，面向深處）
        var player = new GameObject("Player");
        player.transform.position = new Vector3(0f, 0.02f, -hz + 1.5f);
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.75f;
        cc.radius = 0.3f;
        cc.center = new Vector3(0f, 0.875f, 0f);
        cc.stepOffset = 0.3f;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.white;
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 100f;
        cam.fieldOfView = 75f;
        camGo.AddComponent<AudioListener>();

        var fpc = player.AddComponent<SimpleFirstPersonController>();
        fpc.cameraTransform = camGo.transform;
        fpc.walkSpeed = 1.2f;   // 拿導盲杖慢慢走
        fpc.runSpeed = 2.5f;

        var cane = player.AddComponent<CaneTapGlow>();
        cane.cam = cam;
        cane.glowMaterial = MakeGlowMaterial();

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        SetBuildOrder();
        Debug.Log("[WhiteStart] 場景完成：" + ScenePath + "（左鍵或 E 敲地面），已設為 Build Settings 的第一個場景。");
    }

    // ───────── 房間面：網格＋牆角陰影貼圖 ─────────
    static void Face(Transform parent, string name, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 inward,
                     float uLen, float vLen, float brightness)
    {
        var mesh = new Mesh { name = name + "_Mesh" };
        mesh.vertices = new[] { v0, v1, v2, v3 };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        bool front = Vector3.Dot(Vector3.Cross(v1 - v0, v2 - v0), inward) > 0f;
        mesh.triangles = front ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, Gen + "/" + name + "_Mesh.asset");

        var tex = MakeAOTexture(name, uLen, vLen, brightness);
        var mat = MakeUnlitMaterial("M_" + name, tex);

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        go.isStatic = true;
    }

    // 每個面依實際公尺尺寸產生貼圖：越靠近邊界（牆角）越暗，交界處有一道較深的線
    static Texture2D MakeAOTexture(string name, float uLen, float vLen, float brightness)
    {
        const int maxPx = 1024;
        int pw = uLen >= vLen ? maxPx : Mathf.Max(64, Mathf.RoundToInt(maxPx * uLen / vLen));
        int ph = vLen >= uLen ? maxPx : Mathf.Max(64, Mathf.RoundToInt(maxPx * vLen / uLen));
        var px = new Color[pw * ph];
        for (int j = 0; j < ph; j++)
        {
            float v = (j + 0.5f) / ph * vLen;
            for (int i = 0; i < pw; i++)
            {
                float u = (i + 0.5f) / pw * uLen;
                float ao = Edge(u) * Edge(uLen - u) * Edge(v) * Edge(vLen - v);
                float c = Mathf.Clamp01(brightness * ao);
                px[j * pw + i] = new Color(c, c, c, 1f);
            }
        }
        var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, true) { name = "T_" + name };
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 8;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/T_" + name + ".asset");
        return tex;
    }

    // 到某條邊的距離 d（公尺）→ 該邊造成的明暗
    static float Edge(float d)
    {
        d = Mathf.Max(0f, d);
        return 1f - 0.16f * Mathf.Exp(-d / 0.9f) - 0.30f * Mathf.Exp(-d / 0.07f);
    }

    static void AddCollider(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject("Col_" + name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = size;
        go.isStatic = true;
    }

    // ───────── 材質 ─────────
    static bool IsURP()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        return rp != null && !rp.GetType().Name.Contains("HD");
    }

    static Material MakeUnlitMaterial(string key, Texture2D tex)
    {
        Shader sh = IsURP() ? Shader.Find("Universal Render Pipeline/Unlit") : null;
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        var m = new Material(sh) { name = key };
        foreach (var p in new[] { "_BaseMap", "_MainTex" })
            if (m.HasProperty(p)) m.SetTexture(p, tex);
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, Color.white);
        AssetDatabase.CreateAsset(m, Gen + "/" + key + ".mat");
        return m;
    }

    // 敲擊發光：柔邊圓形漸層，半透明
    static Material MakeGlowMaterial()
    {
        const int s = 128;
        var px = new Color[s * s];
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);
                px[y * s + x] = new Color(1f, 1f, 1f, a);
            }
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "T_TapGlow" };
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, Gen + "/T_TapGlow.asset");

        Shader sh = IsURP() ? Shader.Find("Universal Render Pipeline/Unlit") : null;
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh) { name = "M_TapGlow" };
        foreach (var p in new[] { "_BaseMap", "_MainTex" })
            if (m.HasProperty(p)) m.SetTexture(p, tex);
        var c = new Color(1f, 0.9f, 0.25f, 0.9f);
        foreach (var p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p)) m.SetColor(p, c);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, Gen + "/M_TapGlow.mat");
        return m;
    }

    // 白色場景放第一個，其餘已生成的場景接在後面，原有的其他場景保留
    static void SetBuildOrder()
    {
        var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
        foreach (var p in OtherScenes)
            if (File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
        foreach (var s in EditorBuildSettings.scenes)
            if (!list.Exists(x => x.path == s.path)) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
