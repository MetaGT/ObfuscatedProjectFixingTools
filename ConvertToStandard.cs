// Put this file in a folder named "Editor" inside Assets.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ConvertToStandard
{
    [MenuItem("Tools/Convert Selected Materials To Standard")]
    [MenuItem("Assets/Convert To Standard Shader")]
    static void Convert()
    {
        Shader standard = Shader.Find("Standard");
        Shader specular = Shader.Find("Standard (Specular setup)");
        int count = 0;

        // DeepAssets also picks up materials inside selected folders
        foreach (Material m in Selection.GetFiltered<Material>(SelectionMode.DeepAssets))
        {
            if (m.shader == standard || m.shader == specular) continue;

            string path = AssetDatabase.GetAssetPath(m);
            if (!path.EndsWith(".mat"))
            {
                Debug.LogWarning($"Skipped '{m.name}': it's embedded in a model. Extract it first.", m);
                continue;
            }

            Undo.RecordObject(m, "Convert To Standard");
            ConvertMaterial(m, standard, specular);
            EditorUtility.SetDirty(m);
            count++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Converted {count} material(s) to Standard.");
    }

    static void ConvertMaterial(Material m, Shader standard, Shader specular)
    {
        // Read everything BEFORE swapping shaders
        var p = new Saved(m);

        var albedo = p.Tex("_BaseMap", "_BaseColorMap", "_MainTex", "_BaseColorTexture", "_AlbedoMap", "_Albedo", "_Diffuse", "baseColorTexture");
        var normal = p.Tex("_BumpMap", "_NormalMap", "_Normal", "_NormalTex", "normalTexture");
        var metal = p.Tex("_MetallicGlossMap", "_MetallicMap", "_Metallic", "_MetalTex");
        var mask = p.Tex("_MaskMap"); // HDRP: R = metal, G = AO, A = smoothness
        var spec = p.Tex("_SpecGlossMap", "_SpecularColorMap");
        var occlusion = p.Tex("_OcclusionMap", "_Occlusion", "_AOMap", "occlusionTexture");
        var height = p.Tex("_ParallaxMap", "_HeightMap");
        var emission = p.Tex("_EmissionMap", "_EmissiveColorMap", "_Emission", "emissiveTexture");
        var detailMask = p.Tex("_DetailMask");
        var detailAlbedo = p.Tex("_DetailAlbedoMap");
        var detailNormal = p.Tex("_DetailNormalMap");

        Color color = p.Color(Color.white, "_BaseColor", "_Color", "baseColorFactor");
        Color emissionColor = p.Color(Color.black, "_EmissionColor", "_EmissiveColor", "emissiveFactor");
        float metallic = p.Float(0f, "_Metallic", "metallicFactor");
        float smoothness = p.Float(-1f, "_Smoothness", "_Glossiness");
        if (smoothness < 0f) smoothness = 1f - p.Float(0.5f, "_Roughness", "roughnessFactor");

        bool emissive = m.IsKeywordEnabled("_EMISSION") ||
            ((m.globalIlluminationFlags & MaterialGlobalIlluminationFlags.EmissiveIsBlack) == 0
             && emissionColor.maxColorComponent > 0f);

        // 0 = Opaque, 1 = Cutout, 2 = Fade, 3 = Transparent
        int mode = (int)p.Float(0f, "_Mode");
        if (p.Float(0f, "_Surface", "_SurfaceType") == 1f)
            mode = p.Float(0f, "_Blend", "_BlendMode") == 0f ? 2 : 3;
        else if (p.Float(0f, "_AlphaClip", "_AlphaCutoffEnable") == 1f)
            mode = 1;

        bool useSpecular = p.Float(1f, "_WorkflowMode") == 0f;
        m.shader = useSpecular ? specular : standard;

        SetTex(m, "_MainTex", albedo, null);
        SetTex(m, "_BumpMap", normal, "_NORMALMAP");
        SetTex(m, "_OcclusionMap", occlusion ?? mask, null);
        SetTex(m, "_ParallaxMap", height, "_PARALLAXMAP");
        SetTex(m, "_DetailMask", detailMask, null);
        SetTex(m, "_DetailAlbedoMap", detailAlbedo, null);
        SetTex(m, "_DetailNormalMap", detailNormal, null);
        SetKeyword(m, "_DETAIL_MULX2", detailAlbedo != null || detailNormal != null);

        if (useSpecular)
        {
            SetTex(m, "_SpecGlossMap", spec, "_SPECGLOSSMAP");
            m.SetColor("_SpecColor", p.Color(new Color(0.2f, 0.2f, 0.2f), "_SpecColor", "_SpecularColor"));
        }
        else
        {
            SetTex(m, "_MetallicGlossMap", metal ?? mask, "_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", metallic);
        }

        m.SetColor("_Color", color);
        m.SetFloat("_Glossiness", smoothness);
        m.SetFloat("_GlossMapScale", p.Float(smoothness, "_GlossMapScale", "_Smoothness"));
        float channel = p.Float(0f, "_SmoothnessTextureChannel");
        m.SetFloat("_SmoothnessTextureChannel", channel);
        SetKeyword(m, "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", channel == 1f);

        m.SetFloat("_BumpScale", p.Float(1f, "_BumpScale", "_NormalScale"));
        m.SetFloat("_OcclusionStrength", p.Float(1f, "_OcclusionStrength"));
        m.SetFloat("_Parallax", p.Float(0.02f, "_Parallax"));
        m.SetFloat("_DetailNormalMapScale", p.Float(1f, "_DetailNormalMapScale"));
        m.SetFloat("_Cutoff", p.Float(0.5f, "_Cutoff", "_AlphaCutoff"));

        SetTex(m, "_EmissionMap", emission, null);
        // A map with a black color would show nothing
        if (emission != null && emissionColor.maxColorComponent == 0f) emissionColor = Color.white;
        m.SetColor("_EmissionColor", emissive ? emissionColor : Color.black);
        SetKeyword(m, "_EMISSION", emissive);
        m.globalIlluminationFlags = emissive
            ? MaterialGlobalIlluminationFlags.BakedEmissive
            : MaterialGlobalIlluminationFlags.EmissiveIsBlack;

        SetMode(m, mode);
    }

    static void SetTex(Material m, string name, Saved.Texture_ t, string keyword)
    {
        m.SetTexture(name, t?.texture);
        if (t != null)
        {
            m.SetTextureScale(name, t.scale);
            m.SetTextureOffset(name, t.offset);
        }
        if (keyword != null) SetKeyword(m, keyword, t != null);
    }

    static void SetKeyword(Material m, string keyword, bool on)
    {
        if (on) m.EnableKeyword(keyword);
        else m.DisableKeyword(keyword);
    }

    static void SetMode(Material m, int mode)
    {
        m.SetFloat("_Mode", mode);
        m.SetOverrideTag("RenderType", mode == 0 ? "" : mode == 1 ? "TransparentCutout" : "Transparent");
        m.SetInt("_SrcBlend", (int)(mode == 2 ? BlendMode.SrcAlpha : BlendMode.One));
        m.SetInt("_DstBlend", (int)(mode >= 2 ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        m.SetInt("_ZWrite", mode >= 2 ? 0 : 1);
        SetKeyword(m, "_ALPHATEST_ON", mode == 1);
        SetKeyword(m, "_ALPHABLEND_ON", mode == 2);
        SetKeyword(m, "_ALPHAPREMULTIPLY_ON", mode == 3);
        m.renderQueue = mode == 0 ? -1 : mode == 1 ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Transparent;
    }

    // Reads the material's saved data, which survives even if its shader is missing (pink)
    class Saved
    {
        public class Texture_
        {
            public Texture texture;
            public Vector2 scale, offset;
        }

        readonly Material mat;
        readonly Dictionary<string, Texture_> textures = new Dictionary<string, Texture_>();
        readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();

        public Saved(Material m)
        {
            mat = m;
            var so = new SerializedObject(m);

            foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_TexEnvs"))
            {
                var v = e.FindPropertyRelative("second");
                var tex = v.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
                if (tex == null) continue;
                textures[e.FindPropertyRelative("first").stringValue] = new Texture_
                {
                    texture = tex,
                    scale = v.FindPropertyRelative("m_Scale").vector2Value,
                    offset = v.FindPropertyRelative("m_Offset").vector2Value
                };
            }
            foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_Floats"))
                floats[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").floatValue;
            foreach (SerializedProperty e in so.FindProperty("m_SavedProperties.m_Colors"))
                colors[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").colorValue;
        }

        // Prefer properties the current shader really uses, then fall back to any saved one
        bool Find<T>(Dictionary<string, T> d, string[] names, out T value)
        {
            foreach (var n in names)
                if (mat.HasProperty(n) && d.TryGetValue(n, out value)) return true;
            foreach (var n in names)
                if (d.TryGetValue(n, out value)) return true;
            value = default;
            return false;
        }

        public Texture_ Tex(params string[] names) => Find(textures, names, out var v) ? v : null;
        public float Float(float fallback, params string[] names) => Find(floats, names, out var v) ? v : fallback;
        public Color Color(Color fallback, params string[] names) => Find(colors, names, out var v) ? v : fallback;
    }
}
