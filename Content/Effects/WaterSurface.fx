#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float4x4 ViewProjection;
float4 VpRow0;
float4 VpRow1;
float4 VpRow2;
float3 CameraPosition;
float2 WorldOriginOffset;
float TimeSeconds;
float Daylight;
float Brightness;
float3 FogColor;
float3 HorizonColor;
float3 ZenithColor;
float3 SunDirection;
float3 SunGlowColor;
float SunHorizonGlow;
float RainCover;
float SnowCover;
float3 WaterShallowTint;
float3 WaterDeepTint;
float WaterBrightness;
float OutdoorTintStrength;
float OutdoorDesat;
float3 OutdoorTint;
float WaterFog;
float AtmosphereFog;
float FogStart;
float FogEnd;
float PsxVertexSnap;
float AspectRatio;
float2 NearFar;
float2 ReflGridSize;
float SceneUvFlipY;
float HasSceneColor;
float HasSceneDepth;
float4 SplashPos[8];
float4 SplashMeta[8];

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Wrap; AddressV = Wrap; };

texture SceneColorTexture;
sampler SceneColorSampler = sampler_state { Texture = <SceneColorTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

texture SceneDepthTexture;
sampler SceneDepthSampler = sampler_state { Texture = <SceneDepthTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct VSInput { float4 Position : POSITION0; float4 Color : COLOR0; float2 Uv : TEXCOORD0; };
struct VSOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
    float3 WorldPos : TEXCOORD1;
    float Distance : TEXCOORD2;
    float4 ClipPos : TEXCOORD3;
    float4 BiomeTint : TEXCOORD4;
};

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    output.WorldPos = input.Position.xyz;
    float4 clipPos = mul(input.Position, ViewProjection);
    output.ClipPos = clipPos;
    output.Position = clipPos;

    float snapFlag = step(0.5, PsxVertexSnap);
    float wFlag = step(0.001, output.Position.w);
    float snapEnabled = snapFlag * wFlag;
    float safeSnap = lerp(1.0, PsxVertexSnap, snapFlag);
    float safeW = lerp(1.0, output.Position.w, wFlag);
    float2 grid = float2(safeSnap * max(AspectRatio, 0.5), safeSnap);
    float2 ndc = output.Position.xy / safeW;
    float2 snapped = (floor(ndc * grid + 0.5) / grid) * safeW;
    output.Position.xy = lerp(output.Position.xy, snapped, snapEnabled);

    float3 camDelta = input.Position.xyz - CameraPosition;
    float radialDist = sqrt(dot(camDelta, camDelta) + 0.00001);
    output.Distance = AtmosphereFog > 0.5 ? radialDist : output.Position.w;
    output.Color = input.Color;
    output.Uv = input.Uv;
    output.BiomeTint = float4(1.0, 1.0, 1.0, 0.0);
    if (input.Uv.x >= 1.0)
    {
        float2 packed = floor(input.Uv);
        float red = floor((packed.x - 1.0) / 64.0);
        float green = packed.x - 1.0 - red * 64.0;
        float blue = fmod(packed.y, 32.0);
        output.BiomeTint = float4(red / 31.0, green / 63.0, blue / 31.0, 1.0);
        output.Uv = input.Uv - packed;
    }
    return output;
}

float2 ToSampleUv(float2 screenUv)
{
    return float2(screenUv.x, lerp(screenUv.y, 1.0 - screenUv.y, SceneUvFlipY));
}

float LinearizeDepth(float d)
{
    return (NearFar.x * NearFar.y) / max(NearFar.y - d * (NearFar.y - NearFar.x), 0.0001);
}

float SampleSplashFoam(float2 qPos, float fragY, float pHash, float4 sp, float4 sm)
{
    float fade = sp.w;
    float active = step(0.001, fade) * step(abs(fragY - sm.x), 0.85);
    float2 dv = qPos - sp.xy;
    float dist = sqrt(dot(dv, dv) + 0.0001);
    float r = sp.z;
    float t = sm.y;
    float ring = (1.0 - smoothstep(0.06, 0.22, abs(dist - r))) * step(0.10 + t * 0.55, pHash);
    float center = (1.0 - smoothstep(0.0, max(0.05, r * 0.65), dist)) * (1.0 - smoothstep(0.08, 0.36, t)) * step(0.18 + t * 0.70, pHash);
    return max(ring, center) * fade * active;
}

void ComputeLightAndFog(VSOutput input, out float depthBlocks, out float sky, out float block, out float light, out float fog, out float3 fogCol)
{
    float gByte = floor(input.Color.g * 255.0 + 0.5);
    float depthVal = floor((gByte + 0.01) * 0.0625);
    depthBlocks = max(1.0, depthVal);
    sky = gByte - depthVal * 16.0;
    block = floor(input.Color.b * 255.0 + 0.5);
    float level = max(block, max(0.0, sky - (14.0 - floor(Daylight + 0.00001))));
    float minimum = 0.025 + 0.12 * Brightness;
    light = minimum + (1.0 - minimum) * pow(max(saturate(level / 14.0), 0.00001), 1.7);

    fogCol = FogColor;
    if (WaterFog > 0.5)
    {
        fog = 1.0 - exp(-max(0.0, input.Distance) * 0.1);
    }
    else if (AtmosphereFog > 0.5)
    {
        float fogT = saturate((input.Distance - FogStart) / (abs(FogEnd - FogStart) + 0.001));
        fog = fogT * fogT * (3.0 - 2.0 * fogT);
        float3 toFrag = input.WorldPos - CameraPosition;
        float3 dir = toFrag * rsqrt(dot(toFrag, toFrag) + 0.00001);
        float up = saturate(dir.y * 0.8 + 0.15);
        fogCol = lerp(HorizonColor, ZenithColor, up * up * lerp(0.55, 0.14, saturate(RainCover + SnowCover)));
        if (SunHorizonGlow > 0.001)
        {
            float sunDot = saturate(dot(dir, SunDirection));
            float s2 = sunDot * sunDot;
            fogCol += SunGlowColor * (s2 * s2 * sunDot * SunHorizonGlow * 0.55);
        }
    }
    else
    {
        fog = saturate((input.Distance - FogStart) / (abs(FogEnd - FogStart) + 0.001));
    }
}

float ComputeSplashRings(VSOutput input, float isTop, float pHash)
{
    if (isTop <= 0.5) return 0.0;
    float2 qPos = (floor(input.WorldPos.xz * 16.0) + 0.5) * 0.0625;
    float foam = 0.0;
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[0], SplashMeta[0]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[1], SplashMeta[1]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[2], SplashMeta[2]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[3], SplashMeta[3]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[4], SplashMeta[4]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[5], SplashMeta[5]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[6], SplashMeta[6]);
    foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[7], SplashMeta[7]);
    return saturate(foam);
}

float4 PSMainLegacy(VSOutput input) : COLOR0
{
    float depthBlocks, sky, block, light, fog;
    float3 fogCol;
    ComputeLightAndFog(input, depthBlocks, sky, block, light, fog, fogCol);

    float isTop = step(0.95, input.Color.r);
    float2 pCell = floor((input.WorldPos.xz + WorldOriginOffset) * 16.0);
    float pHash = frac(sin(dot(frac(pCell * 0.015625) * 64.0, float2(12.9898, 78.233))) * 43758.5453);
    float foam = ComputeSplashRings(input, isTop, pHash);

    float4 baseTex = tex2D(TextureSampler, saturate(input.Uv));
    float texLum = saturate(0.62 + max(baseTex.r, max(baseTex.g, baseTex.b)) * 0.45);
    float3 waterCol = lerp(baseTex.rgb, input.BiomeTint.rgb * texLum, input.BiomeTint.a);
    float3 lit = waterCol * input.Color.r * light;
    if (OutdoorTintStrength > 0.001)
    {
        float skyLit = max(0.0, sky - (14.0 - floor(Daylight + 0.00001)));
        float blockProtect = 1.0 - smoothstep(4.0, 12.0, block);
        float outMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * OutdoorTintStrength;
        float waterLuma = dot(lit, float3(0.299, 0.587, 0.114));
        lit = lerp(lit, float3(waterLuma, waterLuma, waterLuma), outMask * OutdoorDesat);
        lit *= lerp(float3(1.0, 1.0, 1.0), OutdoorTint, outMask);
    }
    float alphaOut = baseTex.a * input.Color.a;
    if (foam > 0.001)
    {
        float3 foamCol = float3(0.95, 0.98, 1.0) * light;
        lit = lerp(lit, foamCol, foam * 0.88);
        alphaOut = max(alphaOut, foam * 0.90);
    }
    return float4(lerp(lit, fogCol, fog), saturate(alphaOut));
}

float4 PSMainEnhanced(VSOutput input) : COLOR0
{
    float depthBlocks, sky, block, light, fog;
    float3 fogCol;
    ComputeLightAndFog(input, depthBlocks, sky, block, light, fog, fogCol);

    float isTop = step(0.95, input.Color.r);
    float2 pCell = floor((input.WorldPos.xz + WorldOriginOffset) * 16.0);
    float pHash = frac(sin(dot(frac(pCell * 0.015625) * 64.0, float2(12.9898, 78.233))) * 43758.5453);
    float foam = ComputeSplashRings(input, isTop, pHash);

    float3 toCam = CameraPosition - input.WorldPos;
    float camDist = sqrt(dot(toCam, toCam) + 0.00001);
    float3 viewDir = toCam / camDist;
    float ndotv = saturate(viewDir.y);

    float invW = 1.0 / max(input.ClipPos.w, 0.0001);
    float2 screenUv = float2(input.ClipPos.x * invW * 0.5 + 0.5, 0.5 - input.ClipPos.y * invW * 0.5);
    float waterViewZ = input.ClipPos.w;
    float sceneDepthNdc = 1.0;
    float rayDepth = depthBlocks;
    float verticalDepth = depthBlocks;
    if (HasSceneDepth > 0.5)
    {
        sceneDepthNdc = tex2D(SceneDepthSampler, ToSampleUv(saturate(screenUv))).r;
        float sceneViewZ = LinearizeDepth(sceneDepthNdc);
        rayDepth = max(0.0, sceneViewZ - waterViewZ);
        verticalDepth = rayDepth * max(0.25, ndotv);
    }

    // Gentle animated voxel texture drift (linear pixel-stepped, zero sine-blob warping).
    float2 wp = input.WorldPos.xz + WorldOriginOffset;
    float2 qwp = (floor(wp * 16.0) + 0.5) * 0.0625;
    float qTime = floor(TimeSeconds * 6.0) * 0.166667;
    float2 animUv = isTop > 0.5
        ? input.Uv + float2(qTime * 0.036, qTime * 0.020)
        : input.Uv + float2(0.0, -qTime * 0.14);
    float4 tex = tex2D(TextureSampler, animUv);

    // Rich clear-turquoise -> deep-blue depth gradient honoring seasonal and rain tints.
    float effDepth = HasSceneDepth > 0.5 ? min(verticalDepth, depthBlocks + 1.5) : depthBlocks;
    float depthT = saturate(1.0 - exp(-effDepth * 0.26));
    float3 shallowCol = lerp(WaterShallowTint, WaterShallowTint * float3(0.68, 1.14, 1.02), saturate(1.0 - RainCover));
    float3 deepCol = WaterDeepTint * float3(0.84, 0.90, 1.06);
    float texWave = saturate(0.72 + max(tex.r, max(tex.g, tex.b)) * 0.34);
    float atmoShallowLuma = max(WaterShallowTint.r, max(WaterShallowTint.g, WaterShallowTint.b));
    float atmoDeepLuma = max(WaterDeepTint.r, max(WaterDeepTint.g, WaterDeepTint.b));
    float3 bioBase = input.BiomeTint.rgb;
    float3 bioShallow = lerp(bioBase * 1.12 + float3(0.04, 0.08, 0.06), bioBase * float3(0.84, 0.90, 0.96), RainCover) * atmoShallowLuma;
    float3 bioDeep = bioBase * float3(0.32, 0.44, 0.58) * (atmoDeepLuma / 0.48);
    float3 bioRgb = texWave * lerp(bioShallow, bioDeep, depthT);
    float3 waterAlbedo = lerp(tex.rgb * lerp(shallowCol, deepCol, depthT), bioRgb, input.BiomeTint.a);
    float3 rgb = waterAlbedo * input.Color.r * light * 1.10 * WaterBrightness;
    float alpha = lerp(0.54, 0.88, depthT);

    float skyVisibility = saturate(sky / 14.0);

    // Faint pixel-quantized webbed caustics on shallow water beds (zero circular dots).
    if (isTop > 0.5 && effDepth < 3.5)
    {
        float2 cUv1 = qwp * 1.35 + float2(qTime * 0.18, qTime * 0.11);
        float2 cUv2 = float2(qwp.x * 1.05 - qwp.y * 0.85, qwp.x * 0.85 + qwp.y * 1.05) + float2(-qTime * 0.14, qTime * 0.16);
        float web1 = 1.0 - abs(frac(cUv1.x + sin(cUv1.y * 3.14159) * 0.16) * 2.0 - 1.0);
        float web2 = 1.0 - abs(frac(cUv2.y + sin(cUv2.x * 3.14159) * 0.16) * 2.0 - 1.0);
        float causticLine = step(0.86, max(web1, web2));
        float shallowMask = (1.0 - smoothstep(0.35, 3.2, effDepth)) * skyVisibility * (1.0 - RainCover * 0.75);
        rgb += float3(0.55, 0.92, 0.96) * light * causticLine * shallowMask * 0.14;
    }

    if (isTop > 0.5)
    {
        // Crisp 1-2 texel pixelated shoreline foam edge where water depth nears zero.
        float shoreFoam = 0.0;
        if (HasSceneDepth > 0.5)
        {
            float shoreDist = min(rayDepth, verticalDepth * 1.35);
            float shoreEdge = 0.22 + sin(qwp.x * 2.4 + qwp.y * 2.0 + qTime * 2.0) * 0.045 + (pHash - 0.5) * 0.04;
            shoreFoam = (1.0 - step(shoreEdge, shoreDist)) * step(sceneDepthNdc, 0.9995) * (1.0 - smoothstep(42.0, 72.0, camDist));
        }

        // Real Screen-Space Reflections (SSR) snapped to a crisp pixel-art grid with
        // horizontal-only scanline ripple strip offsets.
        float3 reflDir = float3(-viewDir.x, max(0.02, viewDir.y), -viewDir.z);
        float3 skyFallback = lerp(HorizonColor, ZenithColor, pow(max(saturate(reflDir.y * 0.9 + 0.08), 0.0001), 0.75)) * lerp(0.35, 1.0, skyVisibility);
        float3 reflColor = skyFallback;
        float fresnel = lerp(0.08, 0.62, pow(max(1.0 - ndotv, 0.0001), 2.8));

        if (HasSceneColor > 0.5 && HasSceneDepth > 0.5)
        {
            float4 rayDirClip = VpRow0 * reflDir.x + VpRow1 * reflDir.y + VpRow2 * reflDir.z;
            float hitFound = 0.0;
            float hitT = 0.0;
            float prevT = 0.0;
            float2 hitUv = screenUv;
            float stepT[10] = { 0.4, 0.85, 1.5, 2.5, 4.0, 6.4, 10.0, 15.5, 24.0, 38.0 };
            float lastT = 0.0;

            [unroll]
            for (int i = 0; i < 10; i++)
            {
                float t = stepT[i];
                float4 sClip = input.ClipPos + rayDirClip * t;
                float sW = sClip.w;
                float sInvW = 1.0 / max(sW, 0.0001);
                float2 sUv = float2(sClip.x * sInvW * 0.5 + 0.5, 0.5 - sClip.y * sInvW * 0.5);
                float inBounds = step(0.002, sUv.x) * step(sUv.x, 0.998)
                               * step(0.002, sUv.y) * step(sUv.y, min(0.998, screenUv.y + 0.015))
                               * step(0.05, sW);
                float dNdc = tex2D(SceneDepthSampler, ToSampleUv(saturate(sUv))).r;
                float hitZ = LinearizeDepth(dNdc);
                float deltaZ = sW - hitZ;
                float stepLen = t - lastT;
                float validHit = inBounds
                               * step(dNdc, 0.9997)
                               * step(waterViewZ - 0.15, hitZ)
                               * step(0.0, deltaZ)
                               * step(deltaZ, max(0.9, stepLen * 1.6))
                               * (1.0 - hitFound);
                hitUv = lerp(hitUv, sUv, validHit);
                hitT = lerp(hitT, t, validHit);
                prevT = lerp(prevT, lastT, validHit);
                hitFound = max(hitFound, validHit);
                lastT = t;
            }

            // One midpoint refinement step to tighten shoreline and tree-trunk alignment.
            if (hitFound > 0.5)
            {
                float midT = 0.5 * (prevT + hitT);
                float4 mClip = input.ClipPos + rayDirClip * midT;
                float mW = mClip.w;
                float mInvW = 1.0 / max(mW, 0.0001);
                float2 mUv = float2(mClip.x * mInvW * 0.5 + 0.5, 0.5 - mClip.y * mInvW * 0.5);
                float mD = tex2D(SceneDepthSampler, ToSampleUv(saturate(mUv))).r;
                float mZ = LinearizeDepth(mD);
                float useMid = step(0.05, mW) * step(0.002, mUv.x) * step(mUv.x, 0.998)
                             * step(0.002, mUv.y) * step(mUv.y, 0.998)
                             * step(waterViewZ - 0.15, mZ) * step(mZ, mW);
                hitUv = lerp(hitUv, mUv, useMid);
            }

            float hasReflUv = hitFound;
            float2 reflUv = hitUv;

            // If no geometry hit, project onto the far sky/cloud dome so real clouds reflect too.
            if (hasReflUv < 0.5)
            {
                float4 farClip = input.ClipPos + rayDirClip * 110.0;
                float fW = farClip.w;
                float fInvW = 1.0 / max(fW, 0.0001);
                float2 fUv = float2(farClip.x * fInvW * 0.5 + 0.5, 0.5 - farClip.y * fInvW * 0.5);
                float fIn = step(0.05, fW) * step(0.002, fUv.x) * step(fUv.x, 0.998)
                          * step(0.002, fUv.y) * step(fUv.y, screenUv.y);
                float fDepth = tex2D(SceneDepthSampler, ToSampleUv(saturate(fUv))).r;
                float skyHit = fIn * step(0.985, fDepth);
                reflUv = lerp(reflUv, fUv, skyHit);
                hasReflUv = max(hasReflUv, skyHit);
            }

            if (hasReflUv > 0.5)
            {
                float2 grid = max(ReflGridSize, float2(64.0, 64.0));
                float rowIdx = floor(reflUv.y * grid.y);
                float rWave = sin(rowIdx * 0.55 + TimeSeconds * 3.0) * 0.60
                            + sin(rowIdx * 1.17 - TimeSeconds * 2.1) * 0.40;
                float rippleAmp = saturate(rayDepth * 0.4) * 2.2;
                float pixelShiftX = floor(rWave * rippleAmp + 0.5);

                float2 baseSnapUv = (floor(reflUv * grid) + 0.5) / grid;
                float shiftedCol = clamp(floor(reflUv.x * grid.x) + pixelShiftX, 0.0, grid.x - 1.0);
                float2 shiftSnapUv = float2((shiftedCol + 0.5) / grid.x, baseSnapUv.y);

                // Prevent foreground banks/rocks from bleeding sideways into ripple strips.
                float sD = tex2D(SceneDepthSampler, ToSampleUv(shiftSnapUv)).r;
                float sZ = LinearizeDepth(sD);
                float2 finalUv = lerp(baseSnapUv, shiftSnapUv, step(waterViewZ - 0.15, sZ));

                float3 sampledRefl = tex2D(SceneColorSampler, ToSampleUv(finalUv)).rgb;
                float edgeX = min(finalUv.x, 1.0 - finalUv.x);
                float edgeY = min(finalUv.y, 1.0 - finalUv.y);
                float edgeFade = smoothstep(0.0, 0.06, min(edgeX, edgeY));
                reflColor = lerp(skyFallback, sampledRefl, edgeFade);
            }
        }

        float reflWeight = fresnel * lerp(0.55, 1.0, skyVisibility) * (1.0 - shoreFoam);
        rgb = lerp(rgb, reflColor, reflWeight);
        alpha += fresnel * 0.16;

        // Tiny, sparse 1-texel-tall horizontal white micro-glint dashes with independent per-cell phase/speed twinkle.
        float lookDownKill = 1.0 - smoothstep(0.62, 0.90, ndotv);
        float daySun = saturate((SunDirection.y - 0.04) * 4.0) * (1.0 - RainCover) * skyVisibility * lookDownKill;
        if (daySun > 0.01)
        {
            float2 gCell = floor(float2(wp.x * 6.0, wp.y * 16.0));
            float2 gWrap = frac(gCell * 0.015625) * 64.0;
            float gHash = frac(sin(dot(gWrap, float2(12.9898, 78.233))) * 43758.5453);
            float gRand = frac(sin(dot(gWrap, float2(269.5, 183.3))) * 43758.5453);
            float gSpeed = 0.45 + frac(gRand * 13.37) * 0.65;
            float gPhase = frac(gRand + TimeSeconds * gSpeed);
            float twinkle = smoothstep(0.0, 0.16, gPhase) * (1.0 - smoothstep(0.18, 0.36, gPhase));
            float glint = step(0.980, gHash) * twinkle * (1.0 - smoothstep(18.0, 56.0, camDist)) * daySun * (1.0 - shoreFoam);
            rgb += float3(0.96, 0.98, 1.0) * light * glint * 0.85;
        }

        // Subtle pixelated raindrop rings on water during active rain.
        if (RainCover > 0.001)
        {
            float rainFade = (1.0 - smoothstep(10.0, 32.0, camDist)) * RainCover * skyVisibility;
            float rWave = sin(qwp.x * 5.2 + qTime * 4.5) * cos(qwp.y * 5.9 - qTime * 4.1);
            float rainSpeck = step(0.84, rWave * 0.5 + pHash * 0.5) * rainFade;
            rgb += float3(0.75, 0.86, 0.95) * light * rainSpeck * 0.22;
        }

        // Combine crisp shoreline edge foam with expanding SplashPos[8] surface foam rings.
        float totalFoam = max(shoreFoam, foam);
        if (totalFoam > 0.001)
        {
            float3 foamCol = float3(0.94, 0.98, 1.0) * light * lerp(1.0, 0.72, RainCover);
            rgb = lerp(rgb, foamCol, totalFoam * 0.90);
            alpha = max(alpha, totalFoam * 0.92);
        }
    }

    return float4(lerp(rgb, fogCol, fog), saturate(alpha * tex.a));
}

technique WaterSurface { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMainLegacy(); } }
technique WaterSurfaceEnhanced { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMainEnhanced(); } }
