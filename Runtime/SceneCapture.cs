using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Baiyuandian.BounceLight
{
    /// <summary>A small copy of the scene, bound globally as <c>_BL2D_SceneTex</c>.</summary>
    // Last in the frame, so the camera stands where it will be drawn from, and after the bounce light, which still reads
    // the copy drawn last.
    [DefaultExecutionOrder(Order)]
    [RequireComponent(typeof(Camera))]
    public sealed class SceneCapture : MonoBehaviour
    {
        internal const int Order = 10001;

        private static readonly int CaptureTexId = Shader.PropertyToID("_BL2D_SceneTex");
        private static readonly int CaptureMinId = Shader.PropertyToID("_BL2D_SceneMin");
        private static readonly int CaptureSizeId = Shader.PropertyToID("_BL2D_SceneSize");
        private static readonly int DrawingId = Shader.PropertyToID("_BL2D_DrawingScene");

        [SerializeField] private BounceLightSettings _settings;

        [Tooltip("Layers the capture renders. Consumers sampling the capture should exclude " +
                 "their own layer to avoid feedback.")]
        [SerializeField] private LayerMask _capturedLayers;

        [Header("Background")]
        [Tooltip("Clear to the main camera's own background color. Disable to author a " +
                 "specific fill instead — the main camera's backgroundColor is only what's " +
                 "actually visible when it clears with Solid Color; on Skybox (or any other) " +
                 "clear mode it isn't, and the capture would inherit whatever fallback that " +
                 "leaves behind.")]
        [SerializeField] private bool _matchMainCameraBackground = true;

        [Tooltip("Used when \"Match Main Camera Background\" is off.")]
        [SerializeField] private Color _backgroundColor = Color.black;

        private static int _overlayLayer = -1;

        private Camera _mainCamera;
        private Camera _captureCamera;
        private RenderTexture _texture;
        private int _consumers;
        private float _captureAccumulator;
        private bool _volumesFrozen;

        // Where the capture camera stands to draw the next copy.
        private WorldArea _placedArea;

        public RenderTexture CaptureTexture => _texture;

        // Bumped once per unique capture; consumers gate rebuild work on this instead of
        // re-deriving from their own cadence.
        public int ContentVersion { get; private set; }

        /// <summary>The share of the full detail the capture is drawn at: of the screen's resolution for a camera that never
        /// moves, of <see cref="BounceLightSettings.CaptureTexelsPerUnit" /> for one that does.</summary>
        public float ResolutionScale { get; set; } = 1f;

        /// <summary>How many times longer than its settings say it waits between captures.</summary>
        public float RefreshScale { get; set; } = 1f;

        /// <summary>Stops capturing; the last capture stays.</summary>
        public bool Paused { get; set; }

        /// <summary>The layer the bounce light's quad is on. It is never captured: the light would feed on
        /// itself.</summary>
        internal static int OverlayLayer
        {
            get
            {
                if (_overlayLayer < 0)
                {
                    _overlayLayer = LayerMask.NameToLayer("TransparentFX");
                }

                return _overlayLayer;
            }
        }

        /// <summary>What the copy shows where nothing was drawn, with alpha 0.</summary>
        internal Color ClearColor { get; private set; }

        /// <summary>The part of the world the copy shows. A copy is drawn after the scripts have run, so it is a frame old
        /// by the time one reads it, and the camera may have moved on.</summary>
        internal WorldArea ContentArea { get; private set; }

        internal Camera CaptureCamera => _captureCamera;

        private void Awake()
        {
            _mainCamera = GetComponent<Camera>();

            if (_capturedLayers.value == 0)
            {
                Debug.LogWarning("[BounceLight2D] captured layers mask is empty — " +
                                 "consumers will sample nothing.", this);
            }

            if (_settings == null)
            {
                Debug.LogWarning("[BounceLight2D] no light settings assigned. Disabling.", this);
                enabled = false;
                return;
            }

            CreateCaptureCamera();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        private void LateUpdate()
        {
            // CaptureFrameInterval is authored as "every N frames at 60 fps"; reinterpreted
            // here as seconds so capture cadence (and the bounce light it feeds) doesn't scale with
            // display refresh — a 120 Hz panel would otherwise double this chain's GPU cost.
            // Unscaled so cadence keeps refreshing during pause and slow motion.
            // No more than two intervals are kept, so a pause or a long frame isn't followed by a run of
            // captures on every frame.
            var captureInterval = CaptureInterval();
            _captureAccumulator = Mathf.Min(_captureAccumulator + Time.unscaledDeltaTime, captureInterval * 2f);

            // A camera that has moved far enough for the copy to stand somewhere else doesn't wait, so there is
            // always a whole margin round the view.
            var area = Area();
            var isDue = _captureAccumulator >= captureInterval || (_settings.MovingCamera && !area.Equals(_placedArea));
            var shouldRender = !Paused && _consumers > 0 && isDue && !area.IsEmpty;

            if (shouldRender)
            {
                Cover(area);

                // Matched for every capture, as the main camera's background may change: the bounce light
                // measures against this clear colour, and an old one would tint an empty scene.
                ApplyBackgroundColor();
                _captureAccumulator = Mathf.Max(0f, _captureAccumulator - captureInterval);

                FreezeVolumes();
            }

            _captureCamera.enabled = shouldRender;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            Shader.SetGlobalFloat(DrawingId, 0f);

            // It may have been switched on for this frame, and nothing would switch it off again.
            if (_captureCamera != null)
            {
                _captureCamera.enabled = false;
            }
        }

        private void OnDestroy()
        {
            ReleaseTexture();
        }

        /// <summary>Puts the capture <paramref name="share" /> (0 to 1) of the way to its next render, so effects that
        /// render on a timer can be spread over different frames.</summary>
        public void SetRenderPhase(float share)
        {
            _captureAccumulator = share * CaptureInterval();
        }

        public void Acquire()
        {
            _consumers++;
        }

        public void Release()
        {
            _consumers = Mathf.Max(0, _consumers - 1);
        }

        // Placed again just before it draws: whatever moved the main camera after LateUpdate carried its child along, and
        // the copy must show the place it says it does. A reflection in the copy would read the texture it is drawn into,
        // so the shaders are told.
        private void OnBeginCamera(ScriptableRenderContext context, Camera drawn)
        {
            if (drawn == _captureCamera)
            {
                Place(_placedArea);
                Shader.SetGlobalFloat(DrawingId, 1f);
            }
        }

        // Only a copy that was drawn is told about: a camera switched on may still not draw, when the frame is skipped.
        private void OnEndCamera(ScriptableRenderContext context, Camera drawn)
        {
            if (drawn != _captureCamera)
            {
                return;
            }

            Shader.SetGlobalFloat(DrawingId, 0f);
            ContentVersion++;
            ContentArea = _placedArea;
            Shader.SetGlobalTexture(CaptureTexId, _texture);
            Shader.SetGlobalVector(CaptureMinId, _placedArea.Min);
            Shader.SetGlobalVector(CaptureSizeId, _placedArea.Size);
        }

        private void CreateCaptureCamera()
        {
            // The main camera's child, so it lives as long as that one, through scene loads too.
            var go = new GameObject("SceneCaptureCamera");
            go.transform.SetParent(transform, false);

            _captureCamera = go.AddComponent<Camera>();
            _captureCamera.orthographic = true;
            _captureCamera.cullingMask = _capturedLayers & ~(1 << OverlayLayer);

            // Deterministic solid-color clear, regardless of the main camera's clear mode.
            _captureCamera.clearFlags = CameraClearFlags.SolidColor;
            ApplyBackgroundColor();

            // Lower depth renders before the main camera, so it's ready the same frame.
            _captureCamera.depth = _mainCamera.depth - 1f;
            _captureCamera.enabled = false;

            // The capture's alpha is the coverage mask, so it must stay an 8-bit ARGB render whatever the
            // pipeline's HDR setting. URP gives an offscreen camera its target's format today, but only "for
            // backward compatibility" (its own comment), so this doesn't lean on it.
            _captureCamera.allowHDR = false;

            // Runtime-created cameras carry no serialized URP data; GetUniversalAdditionalCameraData adds it.
            var cameraData = _captureCamera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false;
        }

        // Stops URP rebuilding the volume stack of a camera that post-processes nothing. The switch builds the stack
        // once, so it needs the volume manager, which isn't up yet in Awake: tried before each render until it is done.
        private void FreezeVolumes()
        {
            if (!_volumesFrozen && VolumeManager.instance.isInitialized)
            {
                _captureCamera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
                _volumesFrozen = true;
            }
        }

        private void ApplyBackgroundColor()
        {
            var background = _matchMainCameraBackground ? _mainCamera.backgroundColor : _backgroundColor;

            // Alpha zeroed so it doubles as a sprite-coverage mask for BounceLight2D.
            background.a = 0f;
            ClearColor = background;
            _captureCamera.backgroundColor = background;
        }

        private float CaptureInterval()
        {
            return _settings.CaptureFrameInterval / 60f * RefreshScale;
        }

        // What a copy drawn now covers: the view, or an area round it that keeps step with the world.
        private WorldArea Area()
        {
            var view = WorldArea.View(_mainCamera);
            if (_settings.MovingCamera)
            {
                // The shadows' taps reach that far past the view's edge.
                var margin = Mathf.Max(_settings.Margin, _settings.Reach);
                return WorldArea.Around(
                    view, margin, _settings.CaptureTexelsPerUnit * ResolutionScale, _settings.GatherDownscale, _placedArea);
            }

            var downscale = Mathf.Max(2, _settings.CaptureDownscale);
            return WorldArea.Of(view,
                Mathf.Max(1, (int)(_mainCamera.pixelWidth * ResolutionScale) / downscale),
                Mathf.Max(1, (int)(_mainCamera.pixelHeight * ResolutionScale) / downscale));
        }

        private void Cover(WorldArea area)
        {
            _placedArea = area;
            Place(area);
            EnsureTexture(area.Width, area.Height);
            _captureCamera.orthographicSize = area.Size.y * 0.5f;
        }

        // Upright even under a rolled camera: the copy is read by its place in the world.
        private void Place(WorldArea area)
        {
            _captureCamera.transform.SetPositionAndRotation(
                new Vector3(area.Center.x, area.Center.y, _mainCamera.transform.position.z), Quaternion.identity);
        }

        private void EnsureTexture(int width, int height)
        {
            if (_texture != null && _texture.width == width && _texture.height == height)
            {
                return;
            }

            ReleaseTexture();

            // URP's RenderGraph rejects depthless camera output textures; 2D content never
            // samples the depth, but the attachment still has to exist.
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "SceneCapture",
                filterMode = FilterMode.Bilinear,
                // Clamp, not the RenderTexture default (Repeat): the bounce light's march walks sample UVs
                // off the edge, and wrapping would fold the opposite side of the screen back in as a
                // seam. Matches the field RTs' convention.
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = true,
                // Auto, never a script-side GenerateMips(): that command can reach the gfx worker
                // outside the frame's command buffer and crashes Vulkan release builds (null
                // VkCommandBuffer in GenerateRenderSurfaceMips). Costs nothing extra — the capture
                // camera only renders on cadence, so auto-mips fire at the same rate.
                autoGenerateMips = true
            };

            _captureCamera.targetTexture = _texture;
        }

        // The camera lets go of it first: Unity logs an error for releasing a camera's target. Until another copy is
        // drawn, the shaders that read one are told there is none.
        private void ReleaseTexture()
        {
            if (_texture == null)
            {
                return;
            }

            Shader.SetGlobalVector(CaptureSizeId, Vector4.zero);
            if (_captureCamera != null)
            {
                _captureCamera.targetTexture = null;
            }

            _texture.Release();
            CoreUtils.Destroy(_texture);
        }
    }
}
