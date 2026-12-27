#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float4x4 ViewProjection;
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
float EnhancedWater;
float EmissiveBoost;
float PsxVertexSnap;
float AspectRatio;
float4 SplashPos[8];
float4 SplashMeta[8];

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Wrap; AddressV = Wrap; };

struct VSInput { float4 Position : POSITION0; float4 Color : COLOR0; float2 Uv : TEXCOORD0; };
struct VSOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
    float3 WorldPos : TEXCOORD1;
    float Distance : TEXCOORD2;
};

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    output.WorldPos = input.Position.xyz;
    output.Position = mul(input.Position, ViewProjection);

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
    return output;
}

float SampleSplashFoam(float2 qPos, float fragY, float pHash, float4 sp, float4 sm)
{
    float fade = sp.w;
    float active = step(0.001, fade) * step(abs(fragY - sm.x), 0.85);
    float2 dv = qPos - sp.xy;
    float dist = sqrt(dot(dv, dv) + 0.0001);
    float r = sp.z;
    float t = sm.y;
    float ringDist = abs(dist - r);
    float ring = (1.0 - smoothstep(0.06, 0.22, ringDist)) * step(0.10 + t * 0.55, pHash);
    float center = (1.0 - smoothstep(0.0, max(0.05, r * 0.65), dist)) * (1.0 - smoothstep(0.08, 0.36, t)) * step(0.18 + t * 0.70, pHash);
    return max(ring, center) * fade * active;
}

float4 PSMain(VSOutput input) : COLOR0
{
    float gByte = floor(input.Color.g * 255.0 + 0.5);
    float depthVal = floor((gByte + 0.01) * 0.0625);
    float depthBlocks = max(1.0, depthVal);
    float sky = gByte - depthVal * 16.0;
    float block = floor(input.Color.b * 255.0 + 0.5);
    float level = max(block, max(0.0, sky - (14.0 - floor(Daylight + 0.00001))));
    float minimum = 0.025 + 0.12 * Brightness;
    float light = minimum + (1.0 - minimum) * pow(max(saturate(level / 14.0), 0.00001), 1.7);

    float fog;
    float3 fogCol = FogColor;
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

    // Top faces are the only water faces emitted with Shade == 1.0 (sides are 0.9 / 0.78, bottom is 0.5).
    float isTop = step(0.95, input.Color.r);
    float2 qPos = (floor(input.WorldPos.xz * 16.0) + 0.5) * 0.0625;
    float2 pCell = floor((input.WorldPos.xz + WorldOriginOffset) * 16.0);
    float pHash = frac(sin(dot(frac(pCell * 0.015625) * 64.0, float2(12.9898, 78.233))) * 43758.5453);

    float foam = 0.0;
    if (isTop > 0.5)
    {
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[0], SplashMeta[0]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[1], SplashMeta[1]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[2], SplashMeta[2]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[3], SplashMeta[3]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[4], SplashMeta[4]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[5], SplashMeta[5]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[6], SplashMeta[6]);
        foam += SampleSplashFoam(qPos, input.WorldPos.y, pHash, SplashPos[7], SplashMeta[7]);
        foam = saturate(foam);
    }

    if (EnhancedWater <= 0.5)
    {
        float4 baseTex = tex2D(TextureSampler, saturate(input.Uv));
        float3 lit = baseTex.rgb * input.Color.r * light;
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

    // Clean classic voxel water with subtle pixelated sky/light reflections:
    // animated blocky texels, smooth depth tint, smooth-angle-weighted pixelated reflection
    // (zero circular Fresnel rings and zero overhead white glare oval), and surface foam rings.
    float2 wp = input.WorldPos.xz + WorldOriginOffset;
    float2 qwp = (floor(wp * 16.0) + 0.5) * 0.0625;
    float qTime = floor(TimeSeconds * 6.0) * 0.166667;
    float2 animUv = input.Uv;
    if (isTop > 0.5)
    {
        float driftX = qTime * 0.042;
        float driftZ = qTime * 0.024;
        float ripple = sin(qwp.x * 0.7 + qTime * 0.9) * cos(qwp.y * 0.6 - qTime * 0.8) * 0.02;
        animUv += float2(driftX + ripple, driftZ - ripple * 0.5);
    }
    else
    {
        animUv += float2(0.0, -qTime * 0.14);
    }

    float4 tex = tex2D(TextureSampler, animUv);
    float depthT = saturate((depthBlocks - 1.0) / 10.0);
    float3 tint = lerp(WaterShallowTint, WaterDeepTint, depthT);
    float3 rgb = tex.rgb * tint * input.Color.r * light * 1.12 * WaterBrightness;
    float alpha = 0.60 + depthT * 0.20;

    if (isTop > 0.5)
    {
        float3 toCam = CameraPosition - input.WorldPos;
        float camDist = sqrt(dot(toCam, toCam) + 0.00001);
        float3 viewDir = toCam / camDist;
        float skyVisibility = saturate(sky / 14.0);

        // Two gentle non-orthogonal waves quantized to the 16-texel voxel grid for blocky reflection facets.
        float w1 = sin(qwp.x * 0.75 + qwp.y * 0.35 + qTime * 0.95);
        float w2 = cos(qwp.x * -0.45 + qwp.y * 0.85 - qTime * 0.78);
        float waveFacet = saturate((w1 * 0.5 + w2 * 0.5) * 0.5 + 0.5);
        float pixelFacet = floor(waveFacet * 4.0 + 0.5) * 0.25;

        // Smooth, un-banded grazing angle reflection (NO floor() on ndotv -> zero circular rings!).
        float smoothAngle = smoothstep(0.08, 0.88, 1.0 - saturate(viewDir.y));
        float reflMask = lerp(0.10, 0.30, smoothAngle) * skyVisibility * (0.72 + 0.28 * pixelFacet);
        float3 skyRefl = lerp(HorizonColor, ZenithColor, 0.30 + 0.45 * pixelFacet);
        rgb = lerp(rgb, skyRefl * lerp(0.45, 1.0, skyVisibility), reflMask);

        // Subtle pixelated sky-shimmer crests (no plastic sheen).
        float crest = step(0.74, pixelFacet) * (1.0 - smoothstep(14.0, 56.0, camDist)) * skyVisibility;
        rgb += skyRefl * crest * 0.09;

        // Subtle directional sun-glint pixel flecks ONLY at low/mid viewing angles (zero overhead glare oval!).
        float lookDownKill = 1.0 - smoothstep(0.55, 0.85, saturate(viewDir.y));
        if (SunDirection.y > 0.04 && skyVisibility > 0.1 && lookDownKill > 0.001)
        {
            float2 vHoriz = float2(-viewDir.x, -viewDir.z);
            float2 sHoriz = SunDirection.xz;
            float2 vNorm = vHoriz * rsqrt(dot(vHoriz, vHoriz) + 0.0001);
            float2 sNorm = sHoriz * rsqrt(dot(sHoriz, sHoriz) + 0.0001);
            float sunAlign = saturate(dot(vNorm, sNorm));
            float sunPow = pow(max(sunAlign, 0.0001), 8.0);
            float glint = sunPow * step(0.75, pixelFacet) * step(0.42, pHash) * lookDownKill * skyVisibility * (0.45 + SunHorizonGlow * 0.55);
            rgb += SunGlowColor * glint * 0.52;
        }

        alpha += smoothAngle * 0.14;

        // Subtle pixelated raindrop rings on water during active rain.
        if (RainCover > 0.001)
        {
            float rainFade = (1.0 - smoothstep(10.0, 32.0, camDist)) * RainCover * skyVisibility;
            float rWave = sin(qwp.x * 5.2 + qTime * 4.5) * cos(qwp.y * 5.9 - qTime * 4.1);
            float rainSpeck = step(0.84, rWave * 0.5 + pHash * 0.5) * rainFade;
            rgb += float3(0.75, 0.86, 0.95) * light * rainSpeck * 0.22;
        }

        if (foam > 0.001)
        {
            float3 foamCol = float3(0.95, 0.98, 1.0) * light;
            rgb = lerp(rgb, foamCol, foam * 0.88);
            alpha = max(alpha, foam * 0.90);
        }
    }

    return float4(lerp(rgb, fogCol, fog), saturate(alpha * tex.a));
}

technique WaterSurface { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMain(); } }
