using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace P11.Tests
{
    public class DesignSystemTests
    {
        [Test]
        public void ThemeAndComponentSheetsArePackaged()
        {
            Assert.NotNull(Resources.Load<ThemeStyleSheet>("P11/P11Theme"));
            Assert.NotNull(Resources.Load<StyleSheet>("P11/App"));
            Assert.NotNull(Resources.Load<StyleSheet>("P11/Components"));
        }

        [Test]
        public void FacesHaveDynamicAtlasesAndBundledSourceFonts()
        {
            foreach (var face in new[] {
                "P11Sprint880", "P11Display880", "P11Display860", "P11Compact860",
                "P11Section700", "P11Section800", "P11Text500", "P11Text550", "P11Text600",
                "P11Text650", "P11Text700", "KodeMono-SemiBold", "P11NotoArabic", "P11NotoJP"
            })
            {
                var asset = Resources.Load<FontAsset>("P11/Fonts/" + face + " SDF");
                Assert.NotNull(asset, face);
                Assert.AreEqual(AtlasPopulationMode.Dynamic, asset.atlasPopulationMode, face);
                Assert.NotNull(asset.sourceFontFile, face);
                Assert.NotNull(asset.material, face);
            }
        }

        [Test]
        public void PanelFallbacksSupplyMissingNameCharactersOffline()
        {
            var settings = Resources.Load<PanelTextSettings>("P11/Typography");
            Assert.NotNull(settings);
            var fonts = settings.fallbackFontAssets;
            CollectionAssert.AreEqual(new[] { "P11Text500 SDF", "P11NotoArabic SDF", "P11NotoJP SDF" },
                fonts.Select(font => font.name).ToArray());
            foreach (char c in "JoãoİИванΑθήναمحمد佐藤")
                Assert.IsTrue(fonts.Any(font => font.HasCharacter(c, false, true)), c.ToString());
        }

        [Test]
        public void EachSharedIconHasATintableMask()
        {
            var catalog = "account alert arrow back bell bin bot calendar check clock close clubs coin commands " +
                "defensive-line down events formation globe group in invitations leagues-and-cups logoff mail " +
                "market mentality menu more next out passing pause play plus pressing refresh search settings " +
                "statistics supporters tempo wallet watch width youth";
            foreach (var name in catalog.Split(' '))
            {
                var icon = Resources.Load<Texture2D>("P11/Icons/" + name);
                Assert.NotNull(icon, name);
                Assert.AreEqual(icon.width, icon.height, name);
                Assert.GreaterOrEqual(icon.width, 66, name);
                Assert.IsTrue(UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(icon.graphicsFormat), name);
            }
        }
    }
}
