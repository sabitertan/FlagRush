using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// Final image pass on the main camera (HDR): exposure, ACES tone mapping, light grade and vignette.
    /// The first-person weapon is drawn afterwards by its own overlay camera.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PostFX : MonoBehaviour
    {
        public float exposure = 1.0f, saturation = 1.0f, vignette = 0.5f, warmth = 0.02f;
        Material mat;

        void Awake()
        {
            var baseMat = Resources.Load<Material>("FR_Post");
            if (baseMat == null || baseMat.shader == null || !baseMat.shader.isSupported) { enabled = false; return; }
            mat = new Material(baseMat);
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (mat == null) { Graphics.Blit(src, dst); return; }
            mat.SetFloat("_Exposure", exposure);
            mat.SetFloat("_Saturation", saturation);
            mat.SetFloat("_Vignette", vignette);
            mat.SetFloat("_Warm", warmth);
            Graphics.Blit(src, dst, mat);
        }
    }
}
