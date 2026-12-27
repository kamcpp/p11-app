// The match officials' models and textures load by their roles' names (Center, Near, Far): a role renamed
// without its files left the stadium unbuilt and the p11-app on its loading screen (P11 todo 1.5.41).
using NUnit.Framework;
using UnityEngine;

namespace P11.Tests
{
    public class OfficialsTests
    {
        [Test]
        public void EveryOfficialsModelAndTexturesLoadByItsRolesName()
        {
            foreach (var role in new[] { "Center", "Near", "Far" })
            {
                string path = "Officials/" + role;
                Assert.IsNotNull(Resources.Load<TextAsset>(path), path);
                Assert.IsNotNull(Resources.Load<Texture2D>(path + "Body"), path + "Body");
                Assert.IsNotNull(Resources.Load<Texture2D>(path + "Head"), path + "Head");
            }
        }
    }
}
