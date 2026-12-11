using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 導盲杖敲地：按滑鼠左鍵或 E，敲擊點會亮起一圈黃光並慢慢淡出，同時在該位置發出「叩」的聲音。
/// 準星對到地面（約 3m 內）就敲那裡；看著前方時則敲在腳前約 1m 的地面。
/// 畫面上方顯示提示文字。
/// </summary>
public class CaneTapGlow : MonoBehaviour
{
    public Camera cam;
    public Material glowMaterial;
    public Color glowColor = new Color(1f, 0.9f, 0.25f, 0.9f);
    public float glowRadius = 0.45f;
    public float fadeTime = 1.8f;
    public float reach = 3f;
    public float tapVolume = 1f;
    [TextArea] public string hint = "請用導盲杖輕敲地面，尋找這個聲音！";
    public int hintFontSize = 30;
    public Color hintColor = new Color(0.6f, 0.6f, 0.6f);

    class Glow { public Transform t; public Renderer r; public float age; }
    readonly List<Glow> glows = new List<Glow>();
    MaterialPropertyBlock mpb;
    AudioClip tapClip;
    Mesh quad;
    GUIStyle style;

    void Start()
    {
        if (cam == null) cam = GetComponentInChildren<Camera>();
        mpb = new MaterialPropertyBlock();
        tapClip = MakeTapClip();
        quad = MakeQuad();
    }

    void Update()
    {
        bool tap = false;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) tap = true;
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) tap = true;
#else
        tap = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.E);
#endif
        if (tap && Cursor.lockState == CursorLockMode.Locked) Tap();

        for (int i = glows.Count - 1; i >= 0; i--)
        {
            var g = glows[i];
            g.age += Time.deltaTime;
            float t = g.age / fadeTime;
            if (t >= 1f)
            {
                Destroy(g.t.gameObject);
                glows.RemoveAt(i);
                continue;
            }
            float a = t < 0.08f ? t / 0.08f : 1f - (t - 0.08f) / 0.92f;   // 快速亮起、慢慢淡出
            var c = glowColor;
            c.a *= a * a;
            g.r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            g.r.SetPropertyBlock(mpb);
            g.t.localScale = Vector3.one * glowRadius * (0.75f + 0.5f * t);
        }
    }

    void Tap()
    {
        if (cam == null) return;
        RaycastHit hit;
        var ray = new Ray(cam.transform.position, cam.transform.forward);
        if (!Physics.Raycast(ray, out hit, reach, ~0, QueryTriggerInteraction.Ignore))
        {
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
            fwd.Normalize();
            Vector3 origin = transform.position + fwd * 1.0f + Vector3.up * 1.5f;
            if (!Physics.Raycast(origin, Vector3.down, out hit, 5f, ~0, QueryTriggerInteraction.Ignore)) return;
        }

        var go = new GameObject("TapGlow");
        go.transform.position = hit.point + hit.normal * 0.005f;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
        go.transform.localScale = Vector3.one * glowRadius * 0.75f;
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = glowMaterial;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        glows.Add(new Glow { t = go.transform, r = mr, age = 0f });

        if (tapClip != null) AudioSource.PlayClipAtPoint(tapClip, hit.point, tapVolume);
    }

    void OnGUI()
    {
        if (string.IsNullOrEmpty(hint)) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = hintFontSize, alignment = TextAnchor.UpperCenter };
            style.normal.textColor = hintColor;
        }
        GUI.Label(new Rect(0f, Screen.height * 0.05f, Screen.width, hintFontSize * 2f), hint, style);
    }

    // 平躺的方形面片（半徑 1），貼著發光漸層貼圖
    static Mesh MakeQuad()
    {
        var m = new Mesh { name = "TapGlowQuad" };
        m.vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f) };
        m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        m.triangles = new[] { 0, 3, 2, 0, 2, 1 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // 程式產生的「叩」聲：短促的噪音＋木頭般的共鳴
    static AudioClip MakeTapClip()
    {
        int rate = 44100;
        int n = (int)(rate * 0.15f);
        var data = new float[n];
        var rnd = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Exp(-t * 55f);
            float noise = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 140f) * 0.5f;
            float tone = Mathf.Sin(2f * Mathf.PI * 1150f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 2450f * t) * 0.25f;
            data[i] = (noise + tone * env) * 0.8f;
        }
        var clip = AudioClip.Create("CaneTap", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
