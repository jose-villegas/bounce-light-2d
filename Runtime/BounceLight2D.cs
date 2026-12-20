using UnityEngine;
using UnityEngine.Rendering;

namespace Baiyuandian.BounceLight
{
    /// <summary>The bounce light: what the sprites in view shade and tint round them, worked out from the
    /// <see cref="SceneCapture" />'s small copy of the scene and laid over the frame.</summary>
    // Late, so the settings' scales are this frame's, and before the capture, which may start its texture over.
    [DefaultExecutionOrder(SceneCapture.Order - 1)]
    [RequireComponent(typeof(Camera))]
    [RequireComponent(typeof(SceneCapture))]
    public sealed class BounceLight2D : MonoBehaviour
    {
        private const int TapCount = 8;

        // The last of the 8 taps reads mip level spread × log₂ 8. With a moving camera it stops at the last level that
        // holds still on the world.
        private const float MaxMovingMipSpread = WorldArea.SteadyMips / 3f;
        private const float OverlayDistance = 5f;

        private static readonly int TapStepScaleId = Shader.PropertyToID("_TapStepScale");
        private static readonly int TapAspectId = Shader.PropertyToID("_TapAspect");
        private static readonly int SideAspectId = Shader.PropertyToID("_SideAspect");
        private static readonly int TapDecayId = Shader.PropertyToID("_TapDecay");
        private static readonly int TapStartId = Shader.PropertyToID("_TapStart");
        private static readonly int MipSpreadId = Shader.PropertyToID("_MipSpread");
        private static readonly int ShadowMipSpreadId = Shader.PropertyToID("_ShadowMipSpread");
        private static readonly int SecondaryWeightId = Shader.PropertyToID("_SecondaryWeight");
        private static readonly int LightTexId = Shader.PropertyToID("_LightTex");
        private static readonly int LightMinId = Shader.PropertyToID("_LightMin");
        private static readonly int LightSizeId = Shader.PropertyToID("_LightSize");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int ShadowStrengthId = Shader.PropertyToID("_ShadowStrength");
        private static readonly int BounceStrengthId = Shader.PropertyToID("_BounceStrength");
        private static readonly int MagnitudeRefId = Shader.PropertyToID("_MagnitudeRef");
        private static readonly int AmbientColorId = Shader.PropertyToID("_AmbientColor");

        [SerializeField] private BounceLightSettings _settings;

        [Tooltip("The sorting layer the light is laid over the scene in: above everything it lights, below the interface.")]
        [SerializeField] private string _sortingLayerName = "Default";
        [Tooltip("Its order in that sorting layer.")]
        [SerializeField] private int _sortingOrder = 32000;

        private Camera _camera;
        private SceneCapture _capture;
        private Material _gatherMaterial;
        private Material _overlayMaterial;
        private RenderTexture _gatherTarget;
        private RenderTexture _workTarget;
        private Mesh _overlayMesh;
        private MeshRenderer _overlayRenderer;
        private Transform _overlayTransform;
        private int _lastContentVersion = -1;
        private WorldArea _lightArea;

        public RenderTexture LightTexture => _workTarget;

        /// <summary>Multiplies the settings' shadow strength, for example to deepen the shadows at night.</summary>
        public float ShadowStrengthScale { get; set; } = 1f;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _capture = GetComponent<SceneCapture>();
        }

        private void OnEnable()
        {
            _capture.Acquire();

            // What was gathered before it was switched off may be of another place.
            _lastContentVersion = -1;
        }

        private void LateUpdate()
        {
            if (_settings == null)
            {
                return;
            }

            // The capture camera renders during the render phase, after LateUpdate, so this
            // reads the previous frame's capture. One frame of staleness is invisible here
            // (the buffer refreshes with each capture anyway) and buys
            // running outside URP's RenderGraph, which rejects mid-render-loop Graphics.Blit.
            var source = _capture.CaptureTexture;
            if (source == null || _capture.ContentVersion == 0)
            {
                SetOverlayVisible(false);
                return;
            }

            if (!EnsureResources())
            {
                enabled = false;
                return;
            }

            var recreated = EnsureTargets(source);
            var rebuild = recreated || _capture.ContentVersion != _lastContentVersion;

            // The blit chain is a pure function of the capture content + these params, so between capture refreshes
            // it would just reproduce last time's pixels — skip it and keep the existing _workTarget bound.
#if UNITY_EDITOR
            // In-editor every frame so the settings stay live-tunable; a gather-param tweak
            // without a rebuild takes effect on the next capture refresh (<= one interval), an
            // overlay-param tweak (read straight from the material, no rebuild needed) is
            // immediate either way.
            PushParameters();
#else
            if (rebuild)
            {
                PushParameters();
            }
#endif

            if (rebuild)
            {
                _lastContentVersion = _capture.ContentVersion;
                PushArea(_capture.ContentArea);
                Graphics.Blit(source, _gatherTarget, _gatherMaterial, 0);
                Graphics.Blit(_gatherTarget, _workTarget, _gatherMaterial, 1);
                _overlayMaterial.SetTexture(LightTexId, _workTarget);
            }

            FitOverlayToFrustum();

            // After a cut to another place, the light of the old one is no use.
            SetOverlayVisible(_lightArea.Overlaps(WorldArea.View(_camera)));
        }

        private void OnDisable()
        {
            _capture.Release();
            SetOverlayVisible(false);
        }

        private void OnDestroy()
        {
            ReleaseTarget(ref _gatherTarget);
            ReleaseTarget(ref _workTarget);

            CoreUtils.Destroy(_gatherMaterial);
            CoreUtils.Destroy(_overlayMaterial);
            CoreUtils.Destroy(_overlayMesh);
        }

        private bool EnsureResources()
        {
            if (_overlayRenderer != null)
            {
                return true;
            }

            var gatherShader = _settings.GatherShader;
            var overlayShader = _settings.OverlayShader;

            // Editor-only fallback, without any hooks — device builds strip shaders only referenced by name.
            if (gatherShader == null)
            {
                gatherShader = Shader.Find("Hidden/BounceLight2D/BounceGather");
            }

            if (overlayShader == null)
            {
                overlayShader = Shader.Find("Hidden/BounceLight2D/BounceOverlay");
            }

            if (gatherShader == null || overlayShader == null)
            {
                Debug.LogWarning("[BounceLight2D] shader references missing — assign " +
                                 "them on the light settings asset; Shader.Find-only " +
                                 "shaders are stripped from builds. Disabling.", this);
                return false;
            }

            _gatherMaterial = new Material(gatherShader);
            _overlayMaterial = new Material(overlayShader);

#if !UNITY_EDITOR
            if (Application.isMobilePlatform)
            {
                _gatherMaterial.EnableKeyword("BL2D_LOW_QUALITY");
            }
#endif

            _overlayRenderer = CreateOverlay();
            _overlayTransform = _overlayRenderer.transform;
            return true;
        }

        // A quad one unit across that the camera carries, scaled to the view each frame.
        private MeshRenderer CreateOverlay()
        {
            var overlay = new GameObject("BounceLightOverlay") { layer = SceneCapture.OverlayLayer };
            overlay.transform.SetParent(transform, false);
            overlay.transform.localPosition = new Vector3(0f, 0f, OverlayDistance);

            _overlayMesh = new Mesh
            {
                name = "BounceLightOverlay",
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f)
                },
                uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            _overlayMesh.UploadMeshData(true);
            overlay.AddComponent<MeshFilter>().sharedMesh = _overlayMesh;

            var overlayRenderer = overlay.AddComponent<MeshRenderer>();
            overlayRenderer.sharedMaterial = _overlayMaterial;
            overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.sortingLayerName = _sortingLayerName;
            overlayRenderer.sortingOrder = _sortingOrder;
            return overlayRenderer;
        }

        private bool EnsureTargets(RenderTexture source)
        {
            // The light buffer is low-frequency (blurred, composited multiplicatively), so it
            // tolerates running well below capture resolution — at the default downscale of 2
            // this quarters the fragment count both passes push. Comparing against the computed
            // size (not the source size) means a live change of the setting also forces a rebuild
            // here, so it's flippable for A/B in play mode without touching the capture itself.
            var width = Mathf.Max(1, source.width / Mathf.Max(1, _settings.GatherDownscale));
            var height = Mathf.Max(1, source.height / Mathf.Max(1, _settings.GatherDownscale));

            if (_gatherTarget == null || _gatherTarget.width != width
                                     || _gatherTarget.height != height)
            {
                ReleaseTarget(ref _gatherTarget);
                ReleaseTarget(ref _workTarget);

                _gatherTarget = CreateTarget(width, height, "BounceLightGather");
                _workTarget = CreateTarget(width, height, "BounceLight");
                return true;
            }

            return false;
        }

        // Gated to capture refreshes outside the editor (see LateUpdate); always run in-editor
        // so the settings stay live-tunable in play mode.
        private void PushParameters()
        {
            // The gather takes its march direction at each pixel from the light field, so only the
            // scalars that turn a unit direction into a UV step go up: the world→UV scale (tap
            // distance over the copy's height) and the aspect that corrects X.
            var area = _capture.ContentArea;
            var stepWorld = _settings.Reach / TapCount;
            _gatherMaterial.SetFloat(TapStepScaleId, stepWorld / area.Size.y);
            _gatherMaterial.SetFloat(TapAspectId, area.Size.x / area.Size.y);

            // A moving camera's copy changes shape as it zooms, and the sideways bounce must not change with it.
            _gatherMaterial.SetFloat(SideAspectId, _settings.MovingCamera ? area.Size.x / area.Size.y : 1f);

            _gatherMaterial.SetFloat(TapDecayId, _settings.TapDecay);
            _gatherMaterial.SetFloat(TapStartId, _settings.TapStart);
            var maxSpread = _settings.MovingCamera ? MaxMovingMipSpread : float.MaxValue;
            _gatherMaterial.SetFloat(MipSpreadId, Mathf.Min(_settings.MipSpread, maxSpread));
            _gatherMaterial.SetFloat(ShadowMipSpreadId, Mathf.Min(_settings.ShadowMipSpread, maxSpread));
            _gatherMaterial.SetFloat(SecondaryWeightId, _settings.SecondaryBounceWeight);

            _overlayMaterial.SetColor(ShadowTintId, _settings.ShadowTint);

            // Clamped so a >1 scale can't push past full.
            _overlayMaterial.SetFloat(ShadowStrengthId,
                Mathf.Clamp01(_settings.ShadowStrength * ShadowStrengthScale));

            // The overlay scales the bounce by how much light falls at each pixel, the main light's
            // included, so the strength goes up without it. The shadow is scaled by that light over
            // the main light's, the reference: 1 where no local light falls, which leaves the
            // shadow at its own strength.
            _overlayMaterial.SetFloat(BounceStrengthId, _settings.BounceStrength);
            _overlayMaterial.SetFloat(MagnitudeRefId, Mathf.Max(AmbientLight.Intensity, 1e-4f));

            // Measured against the capture's clear color so open sky nets to neutral. Outside
            // the editor this (and MagnitudeRefId above) update in lockstep with capture
            // refreshes rather than every display frame — which is when the capture itself last
            // re-matched its clear colour, so it's more correct as well as cheaper.
            _overlayMaterial.SetColor(AmbientColorId, _capture.ClearColor);
        }

        // The light's buffer covers what the copy it was made from shows, wherever the camera is by now.
        private void PushArea(WorldArea area)
        {
            _lightArea = area;
            _gatherMaterial.SetVector(LightMinId, area.Min);
            _gatherMaterial.SetVector(LightSizeId, area.Size);
            _overlayMaterial.SetVector(LightMinId, area.Min);
            _overlayMaterial.SetVector(LightSizeId, area.Size);
        }

        private void FitOverlayToFrustum()
        {
            var height = _camera.orthographicSize * 2f;
            _overlayTransform.localScale = new Vector3(height * _camera.aspect, height, 1f);
        }

        private void SetOverlayVisible(bool visible)
        {
            if (_overlayRenderer != null && _overlayRenderer.enabled != visible)
            {
                _overlayRenderer.enabled = visible;
            }
        }

        private static RenderTexture CreateTarget(int width, int height, string name)
        {
            return new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                // Clamp, not the RenderTexture default (Repeat): the cone-march (Pass 0) and 3×3
                // soften (Pass 1) both sample past the edge, and wrapping would bleed the opposite
                // border back in. Matches the capture and the field RTs.
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private static void ReleaseTarget(ref RenderTexture target)
        {
            if (target == null)
            {
                return;
            }

            if (RenderTexture.active == target)
            {
                RenderTexture.active = null;
            }

            target.Release();
            CoreUtils.Destroy(target);
            target = null;
        }
    }
}
