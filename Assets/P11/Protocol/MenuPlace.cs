// Where a dropdown opens (P11 todo 1.5.78: the notifications list was cut by the window's right edge): under its
// button, its right edge at the button's, never past the window's edges.
using System;

namespace P11.Protocol
{
    public static class MenuPlace
    {
        /// <summary>The left of a menu <paramref name="width"/> wide opened under a button whose right edge is at
        /// <paramref name="buttonRight"/>, in a window <paramref name="windowWidth"/> wide, kept <paramref name="margin"/>
        /// inside both its edges.</summary>
        public static float Left(float buttonRight, float width, float windowWidth, float margin = 8f) =>
            Math.Max(margin, Math.Min(buttonRight - width, windowWidth - width - margin));
    }
}
