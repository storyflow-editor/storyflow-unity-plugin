#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The fonts and images the dialogue templates share, as StoryFlow Editor's template builder
    /// (npm run unity:templates) leaves them in Runtime/UI/Templates: each Rubik font asset dynamic on its TTF at the
    /// settings it was made with, Regular's bold, both fonts' italic, the shadow material, the Dialogue Wheel's outlined
    /// Regular and its looks and each image's sprite settings.
    /// </summary>
    public class TemplateAssetsTests
    {
        private const string Fonts = "Packages/com.storyflow.unity/Runtime/UI/Templates/Fonts";
        private const string Images = "Packages/com.storyflow.unity/Runtime/UI/Templates/Images";

        [TestCase("Rubik-Regular")]
        [TestCase("Rubik-Bold")]
        public void EachFontAssetIsDynamicOnItsTtf(string font)
        {
            var asset = Load<TMP_FontAsset>(Fonts + "/" + font + " SDF.asset");
            Assert.That(asset.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Dynamic));
            Assert.That(asset.faceInfo.pointSize, Is.EqualTo(90));
            Assert.That(asset.atlasPadding, Is.EqualTo(9));
            Assert.That(asset.sourceFontFile, Is.EqualTo(Load<Font>(Fonts + "/" + font + ".ttf")));
        }

        [Test]
        public void RegularTakesBoldFromTheBoldAsset()
        {
            var regular = Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF.asset");
            Assert.That(regular.fontWeightTable[7].regularTypeface, Is.EqualTo(Load<TMP_FontAsset>(Fonts + "/Rubik-Bold SDF.asset")));
        }

        // <i> slants by the italicStyle of the font asset it draws from, which is Bold's after a <b>.
        [TestCase("Rubik-Regular")]
        [TestCase("Rubik-Bold")]
        public void EachFontAssetSlantsItalicByAQuarter(string font)
        {
            Assert.That(Load<TMP_FontAsset>(Fonts + "/" + font + " SDF.asset").italicStyle, Is.EqualTo(25));
        }

        [Test]
        public void TheShadowMaterialDrawsRegularWithAnUnderlay()
        {
            var shadow = Load<Material>(Fonts + "/Rubik-Regular SDF Shadow.mat");
            Assert.That(shadow.shader.name, Is.EqualTo("TextMeshPro/Mobile/Distance Field"));
            Assert.That(shadow.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
            // TextMeshPro takes a material for a font only when it draws from that font's atlas.
            var regular = Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF.asset");
            Assert.That(shadow.GetTexture(ShaderUtilities.ID_MainTex), Is.EqualTo(regular.atlasTexture));
        }

        // The Dialogue Wheel's outlined Regular: Regular again, padded 18 so its distance field holds a 2 du outline.
        [Test]
        public void TheOutlinedFontAssetIsDynamicOnRegularsTtf()
        {
            var asset = Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF Outline.asset");
            Assert.That(asset.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Dynamic));
            Assert.That(asset.faceInfo.pointSize, Is.EqualTo(90));
            Assert.That(asset.atlasPadding, Is.EqualTo(18));
            Assert.That(asset.atlasRenderMode, Is.EqualTo(GlyphRenderMode.SDFAA));
            Assert.That(asset.atlasWidth, Is.EqualTo(1024));
            Assert.That(asset.atlasHeight, Is.EqualTo(1024));
            Assert.That(asset.isMultiAtlasTexturesEnabled, Is.True);
            Assert.That(asset.sourceFontFile, Is.EqualTo(Load<Font>(Fonts + "/Rubik-Regular.ttf")));
            Assert.That(asset.italicStyle, Is.EqualTo(Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF.asset").italicStyle));
            // Saved empty, so the package never holds the glyphs a run of the builder happened to draw.
            var saved = File.ReadAllText(Path.GetFullPath(Fonts + "/Rubik-Regular SDF Outline.asset"));
            StringAssert.Contains("m_GlyphTable: []", saved);
            StringAssert.Contains("m_CharacterTable: []", saved);
        }

        // An outline is a black line along each glyph's edge, as wide inside as outside, with the face dilated by as
        // much, so the glyphs keep their weight and all the black shows outside them: 2 du at the size the text is
        // drawn at. The labels and the rows (20 du) wear the asset's own material, the Line (22.67 du) its shadow preset.
        [TestCase("Rubik-Regular SDF Outline.asset", 20f)]
        [TestCase("Rubik-Regular SDF Outline Shadow.mat", 22.67f)]
        public void EachOutlinedLookDrawsTwoDuOfBlackOutsideTheGlyphs(string file, float fontSize)
        {
            var outlined = Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF Outline.asset");
            var look = file.EndsWith(".mat") ? Load<Material>(Fonts + "/" + file) : outlined.material;
            Assert.That(look.shader.name, Is.EqualTo("TextMeshPro/Mobile/Distance Field"));
            // TextMeshPro takes a material for a font only when it draws from that font's atlas.
            Assert.That(look.GetTexture(ShaderUtilities.ID_MainTex), Is.EqualTo(outlined.atlasTexture));
            Assert.That(look.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(look.GetColor(ShaderUtilities.ID_OutlineColor), Is.EqualTo(Color.black));
            Assert.That(look.GetFloat(ShaderUtilities.ID_WeightNormal), Is.Zero);
            Assert.That(look.GetFloat(ShaderUtilities.ID_WeightBold), Is.Zero);
            float width = look.GetFloat(ShaderUtilities.ID_OutlineWidth);
            Assert.That(look.GetFloat(ShaderUtilities.ID_FaceDilate), Is.EqualTo(width), "the face grows by half the line, so the glyphs keep their weight");
            // The field falls from 0.5 at the edge to 0 over the padding, and TextMeshPro scales the width by P / (P + 1).
            float padding = outlined.atlasPadding;
            float reach = width * padding / (padding + 1) * 2 * padding * fontSize / outlined.faceInfo.pointSize;
            Assert.That(reach, Is.EqualTo(2f).Within(0.001f), "du of black outside each glyph");
        }

        // The Line's preset keeps the shadow material's underlay.
        [Test]
        public void TheLinesOutlinedLookHasTheShadowsUnderlay()
        {
            var line = Load<Material>(Fonts + "/Rubik-Regular SDF Outline Shadow.mat");
            var shadow = Load<Material>(Fonts + "/Rubik-Regular SDF Shadow.mat");
            Assert.That(line.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
            Assert.That(line.GetColor(ShaderUtilities.ID_UnderlayColor), Is.EqualTo(shadow.GetColor(ShaderUtilities.ID_UnderlayColor)));
            foreach (var property in new[] { ShaderUtilities.ID_UnderlayOffsetX, ShaderUtilities.ID_UnderlayOffsetY, ShaderUtilities.ID_UnderlayDilate, ShaderUtilities.ID_UnderlaySoftness })
                Assert.That(line.GetFloat(property), Is.EqualTo(shadow.GetFloat(property)));
            Assert.That(Load<TMP_FontAsset>(Fonts + "/Rubik-Regular SDF Outline.asset").material.IsKeywordEnabled("UNDERLAY_ON"), Is.False, "the labels have no shadow");
        }

        [TestCase("back", 48, 48, true)]
        [TestCase("continue", 48, 48, true)]
        [TestCase("leave", 48, 48, true)]
        [TestCase("keycap-space", 40, 22, false)]
        [TestCase("keycap-esc", 40, 22, false)]
        [TestCase("option-icon", 20, 20, false)]
        [TestCase("rounded-fill", 32, 32, false)]
        public void EachImageIsAnUncompressedSprite(string image, int width, int height, bool drawnSmaller)
        {
            var path = Images + "/" + image + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Assert.That(importer, Is.Not.Null, path + " has no texture importer");
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
            Assert.That(importer.alphaIsTransparency, Is.True);
            Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed));
            Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            // The 48x48 icons are drawn at 32, so they get mipmaps.
            Assert.That(importer.mipmapEnabled, Is.EqualTo(drawnSmaller));
            Assert.That(importer.filterMode, Is.EqualTo(drawnSmaller ? FilterMode.Trilinear : FilterMode.Bilinear));
            var sprite = Load<Sprite>(path);
            Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(width, height)));
            // rounded-fill is sliced 8 in from every edge; the rest are drawn whole.
            Assert.That(sprite.border, Is.EqualTo(image == "rounded-fill" ? new Vector4(8, 8, 8, 8) : Vector4.zero));
        }

        [Test]
        public void TheFontLicenseLiesBesideTheFonts()
        {
            Assert.That(Load<TextAsset>(Fonts + "/Rubik-LICENSE.txt").text, Does.Contain("SIL Open Font License, Version 1.1"));
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path + " is missing");
            return asset;
        }
    }
}
#endif
