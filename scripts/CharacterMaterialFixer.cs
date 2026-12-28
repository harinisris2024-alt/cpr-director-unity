using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProceduralCity
{
    /// <summary>
    /// Fixes extracted character materials (Mixamo style: Ch37_body, Ch37_hair ...):
    /// converts to URP/Lit, puts the *_Diffuse texture in Base Map, the *_Normal in Normal Map,
    /// sets Metallic to 0 (no black / purple skin), and makes hair and lashes alpha-clipped and two-sided.
    /// Select the materials folder (or the materials) in the Project window, then run the menu item.
    /// </summary>
    public static class CharacterMaterialFixer
    {
        [MenuItem("Tools/Procedural City/Fix Selected Character Materials")]
        static void Fix()
        {
            var mats = new List<Material>();
            foreach (string guid in Selection.assetGUIDs)
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.IsValidFolder(p))
                {
                    foreach (string g in AssetDatabase.FindAssets("t:Material", new[] { p }))
                    {
                        var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                        if (m != null) mats.Add(m);
                    }
                }
                else
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                    if (m != null) mats.Add(m);
                }
            }
            if (mats.Count == 0) { Debug.LogWarning("[MatFix] Select the character's materials folder (or the materials) in the Project window first."); return; }

            var urp = Shader.Find("Universal Render Pipeline/Lit");
            if (urp == null) { Debug.LogError("[MatFix] URP Lit shader not found."); return; }

            foreach (var m in mats)
            {
                string n = m.name;
                string low = n.ToLowerInvariant();

                Texture oldMain = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Texture2D diff = FindTex(n + "_Diffuse") ?? FindTex(n + "_BaseColor") ?? FindTex(n + "_Albedo");
                Texture2D nrm = FindTex(n + "_Normal");

                if (m.shader != urp) m.shader = urp;

                Texture baseTex = diff != null ? (Texture)diff : oldMain;
                m.SetTexture("_BaseMap", baseTex);
                m.SetColor("_BaseColor", Color.white);

                if (nrm != null)
                {
                    SetNormalImport(nrm);
                    m.SetTexture("_BumpMap", nrm);
                    m.EnableKeyword("_NORMALMAP");
                }

                m.SetFloat("_Metallic", 0f);
                m.SetTexture("_MetallicGlossMap", null);
                m.DisableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", low.Contains("eye") && !low.Contains("lash") ? 0.8f : 0.3f);

                if (low.Contains("hair") || low.Contains("lash"))
                {
                    m.SetFloat("_AlphaClip", 1f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetFloat("_Cutoff", 0.5f);
                    m.SetFloat("_Cull", 0f);          // two-sided
                    m.renderQueue = 2450;
                }
                EditorUtility.SetDirty(m);
                Debug.Log("[MatFix] " + n + ": base=" + (baseTex != null ? baseTex.name : "NONE") + ", normal=" + (nrm != null ? nrm.name : "none"));
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[MatFix] Done: " + mats.Count + " material(s) fixed.");
        }

        static Texture2D FindTex(string name)
        {
            foreach (string g in AssetDatabase.FindAssets(name + " t:Texture2D"))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            return null;
        }

        static void SetNormalImport(Texture2D t)
        {
            var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
            if (imp != null && imp.textureType != TextureImporterType.NormalMap)
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.SaveAndReimport();
            }
        }
    }
}
