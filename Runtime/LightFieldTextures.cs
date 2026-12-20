using UnityEngine;
using UnityEngine.Rendering;

namespace Baiyuandian.BounceLight
{
    /// <summary>Holds the field, its colour map and the optional gradient pass's input, separate from
    /// <see cref="LightField"/>'s per-tick logic.</summary>
    internal class LightFieldTextures
    {
        private const int FieldPass = 0;
        private const int ColorPass = 1;

        private static readonly int GlobalFieldTexId = Shader.PropertyToID("_BL2D_FieldTex");
        private static readonly int GlobalColorTexId = Shader.PropertyToID("_BL2D_FieldColorTex");
        private static readonly int TexelSizeId = Shader.PropertyToID("_FieldTexelSize");
        private static readonly int DirectionResponseId = Shader.PropertyToID("_DirectionResponse");

        private RenderTexture _field;
        private RenderTexture _gradientInput;
        private RenderTexture _color;
        private LocalKeyword _weightedDirections;
        private Material _accumulateMaterial;
        private Material _gradientMaterial;

        public RenderTexture FieldTexture => _field;

        /// <summary>What colour the local light is at each point: the coloured lights' blended colour times alpha,
        /// alpha the share of the local light that has a colour of its own. Bound globally as <c>_BL2D_FieldColorTex</c>.</summary>
        public RenderTexture ColorTexture => _color;
        public Material AccumulateMaterial => _accumulateMaterial;
        public bool IsReady =>
            _field != null && _accumulateMaterial != null && _gradientMaterial != null;

        public void Initialize(
            int width, int height, int colorDownscale, Shader accumulate, Shader gradient)
        {
            // Prefer the serialized references (from the settings asset) so a device build keeps these Hidden
            // shaders; fall back to Shader.Find in-editor if a slot's unassigned (Find-only would be
            // stripped on device — see the settings' Shaders tooltip).
            _accumulateMaterial = LoadMaterial(accumulate, "Hidden/BounceLight2D/FieldAccumulate");
            _gradientMaterial = LoadMaterial(gradient, "Hidden/BounceLight2D/FieldGradient");
            if (_accumulateMaterial != null)
            {
                _weightedDirections = _accumulateMaterial.shader.keywordSpace.FindKeyword("BL2D_WEIGHTED_DIRECTIONS");
            }

            Resize(width, height, colorDownscale);
        }

        /// <summary>Starts the field over at another size, at rest until the next render fills it.</summary>
        public void Resize(int width, int height, int colorDownscale)
        {
            ReleaseRT(ref _field);
            ReleaseRT(ref _gradientInput);
            ReleaseRT(ref _color);
            _field = CreateRT(width, height, FieldFormat);
            ClearToRest(_field);

            // Colours and shares, all within 0..1, read through a bilinear filter: 8 bits are enough, and a
            // colour changes slowly enough across a light that it needs fewer texels than its brightness.
            var downscale = Mathf.Max(1, colorDownscale);
            _color = CreateRT(
                Mathf.Max(1, width / downscale), Mathf.Max(1, height / downscale), RenderTextureFormat.ARGB32);
            Clear(_color, Color.clear);

            // Texel size is fixed by the RT dimensions, so push it once per size — the gradient pass samples
            // neighbours a texel away to build grad(R).
            if (_gradientMaterial != null)
            {
                _gradientMaterial.SetVector(TexelSizeId, new Vector4(1f / width, 1f / height, 0f, 0f));
            }

            PushGlobalTexture();
        }

        /// <summary>Draw the field and the smaller colour map from the same batch of lights.</summary>
        public void Draw(bool weightedDirections, float response)
        {
            // Older custom accumulate shaders leave GB neutral and need the gradient pass.
            if (_weightedDirections.isValid)
            {
                _accumulateMaterial.SetKeyword(_weightedDirections, weightedDirections);
            }

            if (weightedDirections && _weightedDirections.isValid)
            {
                _accumulateMaterial.SetFloat(DirectionResponseId, response);
                Graphics.Blit(null, _field, _accumulateMaterial, FieldPass);
            }
            else
            {
                if (_gradientInput == null)
                {
                    _gradientInput = CreateRT(_field.width, _field.height, _field.format);
                }

                _gradientMaterial.SetFloat(DirectionResponseId, response);
                Graphics.Blit(_field, _gradientInput, _accumulateMaterial, FieldPass);
                Graphics.Blit(_gradientInput, _field, _gradientMaterial, FieldPass);
            }

            Graphics.Blit(null, _color, _accumulateMaterial, ColorPass);
            PushGlobalTexture();
        }

        public void Dispose()
        {
            // A shader that still samples the map after this (the Editor's scene view) reads no colour.
            Shader.SetGlobalTexture(GlobalColorTexId, Texture2D.blackTexture);
            ReleaseRT(ref _field);
            ReleaseRT(ref _gradientInput);
            ReleaseRT(ref _color);
            DestroyMaterial(ref _accumulateMaterial);
            DestroyMaterial(ref _gradientMaterial);
        }

        private void PushGlobalTexture()
        {
            var tex = FieldTexture;
            if (tex != null)
            {
                Shader.SetGlobalTexture(GlobalFieldTexId, tex);
            }

            if (_color != null)
            {
                Shader.SetGlobalTexture(GlobalColorTexId, _color);
            }
        }

        private static Material LoadMaterial(Shader serialized, string shaderName)
        {
            var shader = serialized != null ? serialized : Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[BounceLight2D] shader '{shaderName}' not found (assign it on the " +
                               "light settings asset for device builds) — the light field will not run.");
                return null;
            }

            return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        // Directions live in G/B as signed 2D vectors (0.5-biased), so the field wants half-float
        // precision where supported.
        private static RenderTextureFormat FieldFormat =>
            SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf
                : RenderTextureFormat.ARGB32;

        private static RenderTexture CreateRT(int width, int height, RenderTextureFormat format)
        {
            var rt = new RenderTexture(width, height, 0, format)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();
            return rt;
        }

        // R = 0: no light added. GB = 0.5: no direction. A = 0: no tag.
        private static void ClearToRest(RenderTexture rt)
        {
            Clear(rt, new Color(0f, 0.5f, 0.5f, 0f));
        }

        private static void Clear(RenderTexture rt, Color color)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, color);
            RenderTexture.active = prev;
        }

        private static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt != null)
            {
                // Blit can leave the last pass bound when the field is resized or disposed.
                if (RenderTexture.active == rt)
                {
                    RenderTexture.active = null;
                }

                rt.Release();
                Release(rt);
                rt = null;
            }
        }

        // Outside play mode (the tests), Destroy is refused.
        private static void Release(Object resource)
        {
            if (Application.isPlaying)
            {
                Object.Destroy(resource);
            }
            else
            {
                Object.DestroyImmediate(resource);
            }
        }

        private static void DestroyMaterial(ref Material mat)
        {
            if (mat != null)
            {
                Release(mat);
                mat = null;
            }
        }
    }
}
