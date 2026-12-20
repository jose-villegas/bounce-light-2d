using UnityEngine;

namespace Baiyuandian.BounceLight
{
    /// <summary>How the light field, the scene capture and the bounce light are drawn. Values can be changed while
    /// they run, except the field's densities, the most lights at once and the shaders, which are read as each is set
    /// up. The field's ceiling and direction response show the next time a light changes.</summary>
    [CreateAssetMenu(menuName = "Bounce Light 2D/Settings", fileName = "BounceLightSettings")]
    public sealed class BounceLightSettings : ScriptableObject
    {
        [Header("Camera")]
        [Tooltip("The camera scrolls or zooms: the light covers a margin round the view and holds still on the world. " +
                 "Switch it off for a camera that never does: it then draws fewer texels.")]
        [SerializeField] private bool _movingCamera = true;

        [Tooltip("With a moving camera, how far past the view the light is drawn, in world units: at least the Reach below, " +
                 "so that what is just outside still casts into view, and more for a fast camera.")]
        [Min(0f)]
        [SerializeField] private float _margin = 1.5f;

        [Header("Field — Resolution")]
        [Tooltip("Field density (texels per world unit). Higher = smoother light; the texture stays small and is only " +
                 "drawn again when a light changes.")]
        [SerializeField] [Range(8, 64)] private int _texelsPerUnit = 32;

        [Tooltip("How many times coarser than the field the light-colour map is, per axis (2 = a quarter of " +
                 "the texels). The map holds what colour the local light is, filtered, so coloured lights " +
                 "blend into each other; 1 follows a small light's colour most closely, at the most cost.")]
        [SerializeField] [Range(1, 4)] private int _colorDownscale = 2;

        [Header("Field — Cadence")]
        [Tooltip("Render the field every Nth frame at 60 fps (reinterpreted as seconds so cost doesn't " +
                 "scale with display refresh — a 120 Hz panel would otherwise double it). The dirty gate " +
                 "still applies: an idle scene never re-renders regardless of this interval.")]
        [SerializeField] [Range(1, 4)] private int _fieldFrameInterval = 1;

        [Header("Field — Lights")]
        [Tooltip("Max simultaneous lights composited per accumulate batch. Capped by the accumulate " +
                 "shader's MAX_STAMPS (32) — raising it past that also needs a shader edit.")]
        [SerializeField] [Range(1, 32)] private int _maxLights = 32;

        [Tooltip("Ceiling on the summed magnitude boost overlapping lights add above the ambient rest " +
                 "(soft-clamped), so overlaps never blow the field's brightness out.")]
        [SerializeField] [Range(1f, 6f)] private float _accumulationCeiling = 3f;

        [Header("Field — Direction")]
        [Tooltip("How strongly local brightness pulls the field direction toward the lights (weight = saturate(localR * this)).")]
        [SerializeField] [Range(0.1f, 5f)] private float _directionResponse = 1f;

        [Tooltip("Blend the directions to nearby lights by how much light each adds. Softens turns at light centres " +
                 "and overlaps. Where directions cancel, the main light takes over. Turn off to use FieldGradient " +
                 "and the direction of increasing brightness as in 0.2.")]
        [SerializeField] private bool _weightedDirections = true;

        [Header("Field — Shaders")]
        [Tooltip("The shaders that draw the field. Assigned here so a build keeps them: it leaves out a hidden shader that " +
                 "is only found by name.")]
        [SerializeField] private Shader _accumulateShader;

        [Tooltip("Works out directions from brightness when Weighted Directions is off or the accumulate shader " +
                 "doesn't support it.")]
        [SerializeField] private Shader _gradientShader;

        [Header("Scene Capture")]
        [Tooltip("With a moving camera, how fine the copy of the scene is, in texels per world unit: the same at every zoom, " +
                 "so its texels stay on the same spots of the world.")]
        [SerializeField] [Range(8, 64)] private int _captureTexelsPerUnit = 24;

        [Tooltip("With a camera that never moves, how many times smaller than the screen the copy of the scene is, per axis.")]
        [SerializeField] [Range(2, 16)] private int _captureDownscale = 8;

        [Tooltip("Capture every Nth frame at 60 fps (counted in seconds, so a faster display costs no more). The " +
                 "bounce light is worked out again with each capture.")]
        [SerializeField] [Range(1, 4)] private int _captureFrameInterval = 2;

        [Header("Bounce Light — March")]
        [Tooltip("How far an object's shadow/bleed reaches, in world units.")]
        [Min(0f)]
        [SerializeField] private float _reach = 1.5f;

        [Tooltip("How many times smaller than the capture the bounce light's buffer is, per axis. The light is soft, " +
                 "so it holds up well below the capture's resolution; 2 costs a quarter of 1.")]
        [Range(1, 4)]
        [SerializeField] private int _gatherDownscale = 2;

        [Tooltip("Per-tap weight decay along the march — lower dies off faster.")]
        [Range(0.1f, 1f)]
        [SerializeField] private float _tapDecay = 0.8f;

        [Tooltip("Taps skipped at the march start so occluders don't fully self-shadow.")]
        [SerializeField] private float _tapStart = 1f;

        [Tooltip("How aggressively the march cone widens — each tap samples a higher mip " +
                 "level (mip = spread × log₂(1 + tapIndex)), capturing averaged scene color " +
                 "over an increasing solid angle. 0 disables (flat march, all mip 0). With a moving camera, " +
                 "past 1.33 changes nothing.")]
        [Range(0f, 2f)]
        [SerializeField] private float _mipSpread = 0.7f;

        [Tooltip("Shadow-specific mip spread — controls distance-dependent penumbra. " +
                 "Higher than the bounce spread means shadows soften faster with distance " +
                 "(sharp at contact, soft far away). 0 uses the bounce spread. With a moving camera, " +
                 "past 1.33 changes nothing.")]
        [Range(0f, 4f)]
        [SerializeField] private float _shadowMipSpread = 1.33f;

        [Header("Bounce Light — Shadow")]
        [Tooltip("How dark a full shadow is: 0 = none, 1 = all the way to the tint.")]
        [Range(0f, 1f)]
        [SerializeField] private float _shadowStrength = 0.35f;

        [Tooltip("The colour a shadow multiplies the scene by at full strength.")]
        [SerializeField] private Color _shadowTint = new Color(0.55f, 0.6f, 0.75f);

        [Header("Bounce Light — Bounce")]
        [Tooltip("How much of its colour an object lends to what is near it.")]
        [Range(0f, 2f)]
        [SerializeField] private float _bounceStrength = 0.25f;

        [Tooltip("Weight of the three secondary bounce directions (±90° and 180° from " +
                 "the primary light direction). 0 = single-direction march (cheapest), " +
                 "1 = all four directions contribute equally (omnidirectional bounce).")]
        [Range(0f, 1f)]
        [SerializeField] private float _secondaryBounceWeight = 0.5f;

        [Header("Bounce Light — Shaders")]
        [Tooltip("Works out the shadow and the bounce: the package's BounceGather, or your own copy of it. Assigned here " +
                 "so a build keeps it.")]
        [SerializeField] private Shader _gatherShader;

        [Tooltip("Lays them over the frame: the package's BounceOverlay, or your own copy of it. Assigned here so a build " +
                 "keeps it.")]
        [SerializeField] private Shader _overlayShader;

        /// <summary>Whether the camera scrolls or zooms.</summary>
        public bool MovingCamera
        {
            get => _movingCamera;
            set => _movingCamera = value;
        }

        /// <summary>How far past the view the light is drawn for a moving camera, in world units.</summary>
        public float Margin
        {
            get => _margin;
            set => _margin = value;
        }

        public int TexelsPerUnit
        {
            get => _texelsPerUnit;
            set => _texelsPerUnit = value;
        }

        public int ColorDownscale
        {
            get => _colorDownscale;
            set => _colorDownscale = value;
        }

        public int FieldFrameInterval
        {
            get => _fieldFrameInterval;
            set => _fieldFrameInterval = value;
        }

        public int MaxLights
        {
            get => _maxLights;
            set => _maxLights = value;
        }

        public float AccumulationCeiling
        {
            get => _accumulationCeiling;
            set => _accumulationCeiling = value;
        }

        public float DirectionResponse
        {
            get => _directionResponse;
            set => _directionResponse = value;
        }

        /// <summary>Blend directions to the lights as the field is drawn. Off uses the brightness gradient.</summary>
        public bool WeightedDirections
        {
            get => _weightedDirections;
            set => _weightedDirections = value;
        }

        public Shader AccumulateShader
        {
            get => _accumulateShader;
            set => _accumulateShader = value;
        }

        public Shader GradientShader
        {
            get => _gradientShader;
            set => _gradientShader = value;
        }

        public int CaptureTexelsPerUnit
        {
            get => _captureTexelsPerUnit;
            set => _captureTexelsPerUnit = value;
        }

        public int CaptureDownscale
        {
            get => _captureDownscale;
            set => _captureDownscale = value;
        }

        public int CaptureFrameInterval
        {
            get => _captureFrameInterval;
            set => _captureFrameInterval = value;
        }

        public float Reach
        {
            get => _reach;
            set => _reach = value;
        }

        public int GatherDownscale
        {
            get => _gatherDownscale;
            set => _gatherDownscale = value;
        }

        public float TapDecay
        {
            get => _tapDecay;
            set => _tapDecay = value;
        }

        public float TapStart
        {
            get => _tapStart;
            set => _tapStart = value;
        }

        public float MipSpread
        {
            get => _mipSpread;
            set => _mipSpread = value;
        }

        /// <summary>The shadow's own mip spread, so it softens faster with distance than the bounce does.
        /// Read as <see cref="MipSpread" /> while it is 0.</summary>
        public float ShadowMipSpread
        {
            get => _shadowMipSpread > 0f ? _shadowMipSpread : _mipSpread;
            set => _shadowMipSpread = value;
        }

        public float ShadowStrength
        {
            get => _shadowStrength;
            set => _shadowStrength = value;
        }

        public Color ShadowTint
        {
            get => _shadowTint;
            set => _shadowTint = value;
        }

        public float BounceStrength
        {
            get => _bounceStrength;
            set => _bounceStrength = value;
        }

        public float SecondaryBounceWeight
        {
            get => _secondaryBounceWeight;
            set => _secondaryBounceWeight = value;
        }

        public Shader GatherShader
        {
            get => _gatherShader;
            set => _gatherShader = value;
        }

        public Shader OverlayShader
        {
            get => _overlayShader;
            set => _overlayShader = value;
        }
    }
}
