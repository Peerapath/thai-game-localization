using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace XInvaderThai
{
    // TextMeshPro 3.0 (Unity 2021.3) can only make a font asset from a Font object, and a Font cannot be
    // loaded from a file at runtime. The FontEngine can load a file, though, so the plugin renders every glyph
    // of the shipped Thai font into a static SDF atlas itself and builds the TMP font asset around it.
    internal static class ThaiFont
    {
        private const int SamplingPointSize = 72;
        private const int Padding = 7;
        private static readonly string[] SdfShaders = { "TextMeshPro/Mobile/Distance Field", "TextMeshPro/Distance Field" };

        private static TMP_FontAsset _asset;
        private static bool _failed;

        private static readonly MethodInfo TryAddGlyphsToTexture = typeof(FontEngine).GetMethod(
            "TryAddGlyphsToTexture", BindingFlags.NonPublic | BindingFlags.Static, null,
            new[] { typeof(List<uint>), typeof(int), typeof(GlyphPackingMode), typeof(List<GlyphRect>), typeof(List<GlyphRect>),
                    typeof(GlyphRenderMode), typeof(Texture2D), typeof(Glyph[]).MakeByRefType() }, null);

        private static readonly MethodInfo ResetAtlasTexture = typeof(FontEngine).GetMethod(
            "ResetAtlasTexture", BindingFlags.NonPublic | BindingFlags.Static);

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = typeof(TMP_FontAsset).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null)
            {
                throw new MissingFieldException(nameof(TMP_FontAsset), name);
            }
            field.SetValue(target, value);
        }

        internal static TMP_FontAsset Get()
        {
            if (_asset != null || _failed)
            {
                return _asset;
            }
            if (ThaiData.BuildId == null)
            {
                _failed = true;
                return null;
            }
            string path = Path.Combine(Plugin.Dir, $"XInvaderThai-{ThaiData.BuildId}.ttf");
            try
            {
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("the font built with th.json is missing", path);
                }
                float started = Time.realtimeSinceStartup;
                _asset = Build(path);
                Plugin.Info($"Thai font {Path.GetFileName(path)}: {_asset.characterTable.Count} characters, " +
                                   $"atlas {_asset.atlasWidth}x{_asset.atlasHeight}, shader {_asset.material.shader.name}, " +
                                   $"{(Time.realtimeSinceStartup - started) * 1000:0} ms");
            }
            catch (Exception e)
            {
                _failed = true;
                _asset = null;
                Plugin.Error($"Could not load Thai font {path}, Thai letters will not show: {e}");
            }
            return _asset;
        }

        private static TMP_FontAsset Build(string path)
        {
            if (TryAddGlyphsToTexture == null || ResetAtlasTexture == null)
            {
                throw new MissingMethodException("FontEngine.TryAddGlyphsToTexture / ResetAtlasTexture");
            }
            FontEngine.InitializeFontEngine();
            if (FontEngine.LoadFontFace(path, SamplingPointSize, 0) != FontEngineError.Success)
            {
                throw new FormatException("FontEngine could not load the font");
            }
            FaceInfo face = FontEngine.GetFaceInfo();

            // The shipped font maps only Thai, the baked Private Use Area glyphs, U+200B and U+00A0.
            var unicodes = new List<uint>();
            var glyphOf = new Dictionary<uint, uint>();
            IEnumerable<uint> candidates = Range(0x0E00, 0x0E7F).Concat(Range(0xE000, 0xF8FF)).Concat(new uint[] { 0x200B, 0x00A0 });
            foreach (uint unicode in candidates)
            {
                if (FontEngine.TryGetGlyphWithUnicodeValue(unicode, GlyphLoadFlags.LOAD_NO_BITMAP, out Glyph g) && g.index != 0)
                {
                    unicodes.Add(unicode);
                    glyphOf[unicode] = g.index;
                }
            }
            List<uint> glyphIndexes = glyphOf.Values.Distinct().ToList();

            foreach (int size in new[] { 2048, 4096 })
            {
                foreach (int height in new[] { size / 2, size })
                {
                    TMP_FontAsset asset = TryBuild(face, unicodes, glyphOf, glyphIndexes, size, height);
                    if (asset != null)
                    {
                        return asset;
                    }
                }
            }
            throw new InvalidOperationException($"{glyphIndexes.Count} glyphs do not fit a 4096x4096 atlas");
        }

        private static IEnumerable<uint> Range(uint first, uint last)
        {
            for (uint u = first; u <= last; u++)
            {
                yield return u;
            }
        }

        private static TMP_FontAsset TryBuild(FaceInfo face, List<uint> unicodes, Dictionary<uint, uint> glyphOf,
                                              List<uint> glyphIndexes, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.Alpha8, false) { name = "XInvaderThai Atlas" };
            ResetAtlasTexture.Invoke(null, new object[] { texture });
            var free = new List<GlyphRect> { new GlyphRect(0, 0, width - 1, height - 1) };
            var used = new List<GlyphRect>();
            object[] args = { new List<uint>(glyphIndexes), Padding, GlyphPackingMode.BestShortSideFit, free, used,
                              GlyphRenderMode.SDFAA, texture, null };
            bool fitted = (bool)TryAddGlyphsToTexture.Invoke(null, args);
            Glyph[] glyphs = (Glyph[])args[7];
            int count = glyphs?.Count(g => g != null) ?? 0;
            if (!fitted || count < glyphIndexes.Count)
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            texture.Apply(false, false);

            TMP_FontAsset asset = ScriptableObject.CreateInstance<TMP_FontAsset>();
            asset.name = "XInvaderThai " + ThaiData.BuildId;
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            SetField(asset, "m_Version", "1.1.0");
            face.scale = Plugin.FontScale;
            asset.faceInfo = face;
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            SetField(asset, "m_AtlasWidth", width);
            SetField(asset, "m_AtlasHeight", height);
            SetField(asset, "m_AtlasPadding", Padding);
            SetField(asset, "m_AtlasRenderMode", GlyphRenderMode.SDFAA);
            SetField(asset, "m_FreeGlyphRects", free);
            SetField(asset, "m_UsedGlyphRects", used);
            asset.atlasTextures = new[] { texture };

            var byIndex = new Dictionary<uint, Glyph>();
            foreach (Glyph glyph in glyphs.Where(g => g != null))
            {
                glyph.atlasIndex = 0;
                byIndex[glyph.index] = glyph;
                asset.glyphTable.Add(glyph);
            }
            foreach (uint unicode in unicodes)
            {
                asset.characterTable.Add(new TMP_Character(unicode, asset, byIndex[glyphOf[unicode]]));
            }

            var material = new Material(FindShader());
            material.SetTexture(ShaderUtilities.ID_MainTex, texture);
            material.SetFloat(ShaderUtilities.ID_TextureWidth, width);
            material.SetFloat(ShaderUtilities.ID_TextureHeight, height);
            material.SetFloat(ShaderUtilities.ID_GradientScale, Padding + 1);
            material.SetFloat(ShaderUtilities.ID_WeightNormal, asset.normalStyle);
            material.SetFloat(ShaderUtilities.ID_WeightBold, asset.boldStyle);
            asset.material = material;
            asset.ReadFontAssetDefinition();
            return asset;
        }

        // Shader.Find fails for shaders only referenced from asset files, so borrow the game's copy.
        private static Shader FindShader()
        {
            foreach (string name in SdfShaders)
            {
                Shader shader = Shader.Find(name);
                if (shader != null && shader.isSupported)
                {
                    return shader;
                }
            }
            Shader found = Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => SdfShaders.Contains(s.name));
            if (found == null)
            {
                throw new InvalidOperationException("no TextMeshPro distance field shader in memory");
            }
            return found;
        }

        // Thai goes first in every fallback list. The Thai font holds only Thai letters, so it never takes
        // over Latin, Korean or Chinese text from the game's own fonts.
        internal static void AttachToAll()
        {
            TMP_FontAsset thai = Get();
            if (thai == null)
            {
                return;
            }
            try
            {
                List<TMP_FontAsset> global = TMP_Settings.fallbackFontAssets;
                if (global != null && !global.Contains(thai))
                {
                    global.Insert(0, thai);
                }
                int attached = 0;
                foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (font == thai)
                    {
                        continue;
                    }
                    if (font.fallbackFontAssetTable == null)
                    {
                        font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    }
                    if (!font.fallbackFontAssetTable.Contains(thai))
                    {
                        font.fallbackFontAssetTable.Insert(0, thai);
                        attached++;
                    }
                }
                if (attached > 0)
                {
                    Plugin.Info($"Thai font attached as fallback to {attached} font assets");
                }
            }
            catch (Exception e)
            {
                Plugin.Error($"Could not attach the Thai font: {e}");
            }
        }
    }
}
