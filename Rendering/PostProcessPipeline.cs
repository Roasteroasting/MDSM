using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;

namespace MDSM.Rendering;

internal sealed class PostProcessPipeline : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectTechnique _bloomExtractTech;
    private readonly EffectTechnique _bloomBlurHTech;
    private readonly EffectTechnique _bloomBlurVTech;
    private readonly EffectTechnique _compositeTech;
    private readonly EffectParameter _texelSizeParam;
    private readonly EffectParameter _targetResParam;
    private readonly EffectParameter _bloomThresholdParam;
    private readonly EffectParameter _bloomKneeParam;
    private readonly EffectParameter _bloomStrengthParam;
    private readonly EffectParameter _exposureParam;
    private readonly EffectParameter _enableTonemapParam;
    private readonly EffectParameter _psxColorLevelsParam;
    private readonly EffectParameter _depthHeatIntensityParam;
    private readonly EffectParameter _sceneTexParam;
    private readonly EffectParameter _bloomTexParam;

    private readonly VertexPositionTexture[] _quad =
    {
        new(new(-1f,  1f, 0f), new(0f, 0f)),
        new(new( 1f,  1f, 0f), new(1f, 0f)),
        new(new( 1f, -1f, 0f), new(1f, 1f)),
        new(new(-1f,  1f, 0f), new(0f, 0f)),
        new(new( 1f, -1f, 0f), new(1f, 1f)),
        new(new(-1f, -1f, 0f), new(0f, 1f)),
    };

    private RenderTarget2D _sceneTarget;
    private RenderTarget2D _bloomA;
    private RenderTarget2D _bloomB;
    private RenderTargetBinding[] _previousTargets;
    private SurfaceFormat _sceneFormat;
    private int _sceneWidth, _sceneHeight;
    private int _bloomWidth, _bloomHeight;
    private bool _sceneActive;
    private bool _useBloom;
    private bool _useTonemap;
    private float _psxColorLevels;
    private float _depthHeatIntensity;

    public bool SupportsHdr => _device.GraphicsProfile == GraphicsProfile.HiDef;
    internal RenderTarget2D SceneTarget => _sceneTarget;

    public static int PsxScale(PsxFilterMode mode) => mode switch
    {
        PsxFilterMode.Subtle => 2,
        PsxFilterMode.Classic => 3,
        PsxFilterMode.Authentic => 4,
        _ => 1
    };

    public static float PsxColorLevels(PsxFilterMode mode) => mode switch
    {
        PsxFilterMode.Subtle => 63f,
        PsxFilterMode.Classic => 31f,
        PsxFilterMode.Authentic => 15f,
        _ => 0f
    };

    public static float PsxVertexSnap(PsxFilterMode mode) => mode switch
    {
        PsxFilterMode.Subtle => 240f,
        PsxFilterMode.Classic => 180f,
        PsxFilterMode.Authentic => 120f,
        _ => 0f
    };

    public PostProcessPipeline(GraphicsDevice device, Effect postProcessEffect)
    {
        _device = device;
        _effect = postProcessEffect.Clone();
        _bloomExtractTech = _effect.Techniques["BloomExtract"];
        _bloomBlurHTech = _effect.Techniques["BloomBlurH"];
        _bloomBlurVTech = _effect.Techniques["BloomBlurV"];
        _compositeTech = _effect.Techniques["Composite"];
        _texelSizeParam = _effect.Parameters["TexelSize"];
        _targetResParam = _effect.Parameters["TargetResolution"];
        _bloomThresholdParam = _effect.Parameters["BloomThreshold"];
        _bloomKneeParam = _effect.Parameters["BloomKnee"];
        _bloomStrengthParam = _effect.Parameters["BloomStrength"];
        _exposureParam = _effect.Parameters["Exposure"];
        _enableTonemapParam = _effect.Parameters["EnableTonemap"];
        _psxColorLevelsParam = _effect.Parameters["PsxColorLevels"];
        _depthHeatIntensityParam = _effect.Parameters["DepthHeatIntensity"];
        _sceneTexParam = _effect.Parameters["SceneTexture"];
        _bloomTexParam = _effect.Parameters["BloomTexture"];
    }

    public bool BeginScene(GameSettings settings, float depthHeatIntensity = 0f)
    {
        _sceneActive = false;
        float clampedHeat = float.IsFinite(depthHeatIntensity) ? Math.Clamp(depthHeatIntensity, 0f, 1f) : 0f;
        bool wantTonemap = settings.PostProcessing && SupportsHdr;
        bool wantPsx = settings.PsxFilter != PsxFilterMode.Off;
        bool wantHeat = clampedHeat > 0.001f;
        if (!wantTonemap && !wantPsx && !wantHeat)
        {
            _depthHeatIntensity = 0f;
            ReleaseTargets(releaseScene: true, releaseBloom: true);
            return false;
        }
        _depthHeatIntensity = clampedHeat;

        int fullW = _device.Viewport.Width;
        int fullH = _device.Viewport.Height;
        if (fullW <= 0 || fullH <= 0) return false;

        int scale = PsxScale(settings.PsxFilter);
        int sceneW = Math.Max(1, fullW / scale);
        int sceneH = Math.Max(1, fullH / scale);
        SurfaceFormat format = wantTonemap ? SurfaceFormat.HalfVector4 : SurfaceFormat.Color;

        EnsureSceneTarget(sceneW, sceneH, format);

        _useTonemap = wantTonemap;
        _useBloom = wantTonemap;
        _psxColorLevels = PsxColorLevels(settings.PsxFilter);

        if (_useBloom)
        {
            int bw = Math.Max(1, sceneW / 4);
            int bh = Math.Max(1, sceneH / 4);
            EnsureBloomTargets(bw, bh);
        }
        else
        {
            ReleaseTargets(releaseScene: false, releaseBloom: true);
        }

        _previousTargets = _device.GetRenderTargets();
        _device.Textures[0] = null;
        _device.Textures[1] = null;
        _device.SetRenderTarget(_sceneTarget);
        _sceneActive = true;
        return true;
    }

    public void EndSceneAndResolve()
    {
        if (!_sceneActive) return;
        _sceneActive = false;

        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        SamplerState prevSampler0 = _device.SamplerStates[0];
        SamplerState prevSampler1 = _device.SamplerStates[1];

        try
        {
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.None;
            _device.RasterizerState = RasterizerState.CullNone;

            if (_useBloom)
            {
                _device.SamplerStates[0] = SamplerState.LinearClamp;
                _device.SamplerStates[1] = SamplerState.LinearClamp;
                // 1. Threshold + 4-tap downsample into BloomA
                _device.Textures[0] = null;
                _device.Textures[1] = null;
                _device.SetRenderTarget(_bloomA);
                _effect.CurrentTechnique = _bloomExtractTech;
                _bloomThresholdParam.SetValue(1.22f);
                _bloomKneeParam.SetValue(0.15f);
                _texelSizeParam.SetValue(new Vector2(1f / _sceneWidth, 1f / _sceneHeight));
                _bloomTexParam.SetValue(_sceneTarget);
                DrawQuad();

                // 2. Horizontal Gaussian blur: BloomA -> BloomB
                _device.Textures[0] = null;
                _device.Textures[1] = null;
                _device.SetRenderTarget(_bloomB);
                _effect.CurrentTechnique = _bloomBlurHTech;
                _texelSizeParam.SetValue(new Vector2(1f / _bloomWidth, 1f / _bloomHeight));
                _bloomTexParam.SetValue(_bloomA);
                DrawQuad();

                // 3. Vertical Gaussian blur: BloomB -> BloomA
                _device.Textures[0] = null;
                _device.Textures[1] = null;
                _device.SetRenderTarget(_bloomA);
                _effect.CurrentTechnique = _bloomBlurVTech;
                _texelSizeParam.SetValue(new Vector2(1f / _bloomWidth, 1f / _bloomHeight));
                _bloomTexParam.SetValue(_bloomB);
                DrawQuad();
            }

            // 4. Composite back to original target (backbuffer or custom test target).
            _device.Textures[0] = null;
            _device.Textures[1] = null;
            _device.SetRenderTargets(_previousTargets);
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _device.SamplerStates[1] = SamplerState.LinearClamp;
            _effect.CurrentTechnique = _compositeTech;
            _enableTonemapParam.SetValue(_useTonemap ? 1f : 0f);
            _bloomStrengthParam.SetValue(0.14f);
            _exposureParam.SetValue(0.88f);
            _psxColorLevelsParam.SetValue(_psxColorLevels);
            _depthHeatIntensityParam?.SetValue(_depthHeatIntensity);
            _targetResParam.SetValue(new Vector2(_sceneWidth, _sceneHeight));
            _sceneTexParam.SetValue(_sceneTarget);
            _bloomTexParam.SetValue(_useBloom ? _bloomA : _sceneTarget);
            _device.Textures[0] = null;
            _device.Textures[0] = _sceneTarget;
            _device.Textures[1] = null;
            _device.Textures[1] = _useBloom ? _bloomA : _sceneTarget;
            DrawQuad();
        }
        finally
        {
            _sceneTexParam.SetValue((Texture2D)null);
            _bloomTexParam.SetValue((Texture2D)null);
            _device.Textures[0] = null;
            _device.Textures[1] = null;
            _device.BlendState = prevBlend;
            _device.DepthStencilState = prevDepth;
            _device.RasterizerState = prevRaster;
            _device.SamplerStates[0] = prevSampler0;
            _device.SamplerStates[1] = prevSampler1;
        }
    }

    private void DrawQuad()
    {
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _quad, 0, 2);
        }
    }

    private void EnsureSceneTarget(int width, int height, SurfaceFormat format)
    {
        if (_sceneTarget != null && !_sceneTarget.IsDisposed
            && _sceneWidth == width && _sceneHeight == height && _sceneFormat == format)
            return;

        _sceneTexParam.SetValue((Texture2D)null);
        _bloomTexParam.SetValue((Texture2D)null);
        _sceneTarget?.Dispose();
        _sceneWidth = width;
        _sceneHeight = height;
        _sceneFormat = format;
        _sceneTarget = new RenderTarget2D(_device, width, height, false, format, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
    }

    private void EnsureBloomTargets(int width, int height)
    {
        if (_bloomA != null && !_bloomA.IsDisposed && _bloomB != null && !_bloomB.IsDisposed
            && _bloomWidth == width && _bloomHeight == height)
            return;

        _bloomTexParam.SetValue((Texture2D)null);
        _bloomA?.Dispose();
        _bloomB?.Dispose();
        _bloomWidth = width;
        _bloomHeight = height;
        _bloomA = new RenderTarget2D(_device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        _bloomB = new RenderTarget2D(_device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
    }

    private void ReleaseTargets(bool releaseScene, bool releaseBloom)
    {
        if (releaseScene && _sceneTarget != null)
        {
            _sceneTexParam.SetValue((Texture2D)null);
            _sceneTarget.Dispose();
            _sceneTarget = null;
            _sceneWidth = _sceneHeight = 0;
        }
        if (releaseBloom && (_bloomA != null || _bloomB != null))
        {
            _bloomTexParam.SetValue((Texture2D)null);
            _bloomA?.Dispose();
            _bloomB?.Dispose();
            _bloomA = _bloomB = null;
            _bloomWidth = _bloomHeight = 0;
        }
    }

    public void Dispose()
    {
        ReleaseTargets(releaseScene: true, releaseBloom: true);
        _effect.Dispose();
    }
}
