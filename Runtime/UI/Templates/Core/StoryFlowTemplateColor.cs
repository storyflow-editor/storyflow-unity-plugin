using UnityEngine;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The colours a template's translucent fills need in a Linear project to look as they do in StoryFlow Editor,
    /// whose browser blends them in sRGB.
    /// </summary>
    public static class StoryFlowTemplateColor
    {
        /// <summary>
        /// <paramref name="authored"/>, a translucent colour drawn over <paramref name="backdrop"/>, solved so that a
        /// Linear project's blend gives what an sRGB blend of it gives: the same alpha, each channel
        /// srgb((lin(a·c + (1 - a)·b) - (1 - a)·lin(b)) / a), where b is the backdrop composited over black. An opaque
        /// or fully clear colour is returned as it is.
        /// </summary>
        public static Color LinearMatch(Color authored, Color backdrop)
        {
            float a = authored.a;
            if (a <= 0f || a >= 1f) return authored;
            var matched = authored;
            for (int i = 0; i < 3; i++)
            {
                float under = backdrop[i] * backdrop.a;
                float blended = ToLinear(a * authored[i] + (1f - a) * under);
                matched[i] = ToSrgb(Mathf.Clamp01((blended - (1f - a) * ToLinear(under)) / a));
            }
            return matched;
        }

        /// <summary>
        /// <paramref name="shade"/>, a translucent colour drawn over a scene the template knows nothing of, solved so that
        /// a Linear project's blend lets the scene through as much as an sRGB blend does, exactly over white, and adds
        /// what it adds over black: the alpha 1 - lin(1 - a) and each channel srgb(lin(a·c) / a'), a' being that alpha,
        /// so black stays black. An opaque or fully clear colour is returned as it is.
        /// </summary>
        public static Color LinearShade(Color shade)
        {
            float a = shade.a;
            if (a <= 0f || a >= 1f) return shade;
            var matched = shade;
            matched.a = 1f - ToLinear(1f - a);
            for (int i = 0; i < 3; i++) matched[i] = ToSrgb(Mathf.Clamp01(ToLinear(a * shade[i]) / matched.a));
            return matched;
        }

        private static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);

        private static float ToSrgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
    }
}
