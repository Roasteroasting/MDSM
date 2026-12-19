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
float WaterFog;
float AtmosphereFog;
float FogStart;
float FogEnd;
float EnhancedWater;
float EmissiveBoost;
float PsxVertexSnap;
float AspectRatio;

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

float4 PSMain(VSOutput input) : COLOR0
{
    float gByte = floor(input.Color.g * 255.0 + 0.5);
    float depthVal = floor((gByte + 0.01) * 0.0625);
    float depthBlocks = max(1.0, depthVal);
    float sky = gByte - depthVal * 16.0;
    float block = floor(input.Color.b * 255.0 + 0.5);
    float level = max(block, max(0.0, sky - (14.0 - floor(Daylight + 0.00001))));
    float minimum = 0.025 + 0.12 * Brightness;
    float light = minimum + (1.0 - minimum) * pow(saturate(level / 14.0), 1.7);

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

    if (EnhancedWater <= 0.5)
    {
        float4 baseTex = tex2D(TextureSampler, saturate(input.Uv));
        float3 lit = baseTex.rgb * input.Color.r * light;
        if (RainCover > 0.001)
        {
            float skyLit = max(0.0, sky - (14.0 - floor(Daylight + 0.00001)));
            float blockProtect = 1.0 - smoothstep(4.0, 12.0, block);
            float rainMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * RainCover;
            float waterLuma = dot(lit, float3(0.299, 0.587, 0.114));
            lit = lerp(lit, float3(waterLuma, waterLuma, waterLuma), rainMask * 0.45);
            lit *= lerp(float3(1.0, 1.0, 1.0), float3(0.68, 0.74, 0.82), rainMask);
        }
        if (SnowCover > 0.001)
        {
            float skyLit = max(0.0, sky - (14.0 - floor(Daylight + 0.00001)));
            float blockProtect = 1.0 - smoothstep(4.0, 12.0, block);
            float snowMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * SnowCover;
            float waterLuma = dot(lit, float3(0.299, 0.587, 0.114));
            lit = lerp(lit, float3(waterLuma, waterLuma, waterLuma), snowMask * 0.32);
            lit *= lerp(float3(1.0, 1.0, 1.0), float3(0.76, 0.86, 0.96), snowMask);
        }
        return float4(lerp(lit, fogCol, fog), baseTex.a * input.Color.a);
    }

    // Top faces are the only water faces emitted with Shade == 1.0 (sides are 0.9 / 0.78, bottom is 0.5).
    float isTop = step(0.95, input.Color.r);

    float3 toCam = CameraPosition - input.WorldPos;
    float camDist = sqrt(dot(toCam, toCam) + 0.00001);
    float3 viewDir = toCam / camDist;
    float distAtten = 1.0 - smoothstep(14.0, 58.0, camDist);
    float angleAtten = smoothstep(0.04, 0.28, saturate(viewDir.y));
    float rippleFade = distAtten * lerp(0.25, 1.0, angleAtten);

    float2 wp = input.WorldPos.xz + WorldOriginOffset;
    float2 animUv = input.Uv;
    if (isTop > 0.5)
    {
        float wx = sin(wp.x * 2.1 + TimeSeconds * 1.45) * 0.032 + sin((wp.x + wp.y) * 1.4 - TimeSeconds * 1.1) * 0.018;
        float wz = cos(wp.y * 1.9 + TimeSeconds * 1.25) * 0.032 + cos((wp.x - wp.y) * 1.5 + TimeSeconds * 0.95) * 0.018;
        animUv += float2(wx, wz) * distAtten + float2(TimeSeconds * 0.045, TimeSeconds * 0.025);
    }
    else
    {
        animUv += float2(sin(input.WorldPos.y * 3.0 + TimeSeconds * 1.5) * 0.015, -TimeSeconds * 0.14);
    }

    float4 tex = tex2D(TextureSampler, animUv);
    float depthT = saturate((depthBlocks - 1.0) / 10.0);
    float3 shallowTint = lerp(float3(0.45, 0.80, 0.98), float3(0.34, 0.44, 0.52), RainCover);
    shallowTint = lerp(shallowTint, float3(0.46, 0.62, 0.74), SnowCover);
    float3 deepTint = lerp(float3(0.10, 0.24, 0.48), float3(0.14, 0.20, 0.27), RainCover);
    deepTint = lerp(deepTint, float3(0.16, 0.27, 0.38), SnowCover);
    float3 tint = lerp(shallowTint, deepTint, depthT);

    float3 rgb = tex.rgb * tint * input.Color.r * light * 1.15 * lerp(1.0, 0.88, RainCover) * lerp(1.0, 0.96, SnowCover);

    float fresnel = 0.0;
    float alpha = 0.54 + depthT * 0.22;

    if (isTop > 0.5)
    {
        // Perturbed ripple normal, attenuated smoothly with distance & grazing angle to eliminate moiré aliasing.
        float nx = (cos(wp.x * 2.8 + TimeSeconds * 1.7) * 0.08 + cos((wp.x + wp.y) * 2.1 - TimeSeconds * 1.35) * 0.05) * rippleFade;
        float nz = (-sin(wp.y * 2.6 + TimeSeconds * 1.55) * 0.08 + sin((wp.x - wp.y) * 2.3 + TimeSeconds * 1.15) * 0.05) * rippleFade;
        float skyVisibility = saturate(sky / 14.0);
        if (RainCover > 0.001)
        {
            // High-frequency raindrop ripple perturbation (frequencies are multiples of 0.1 for exact 20π Far Lands continuity).
            float rainRippleFade = (1.0 - smoothstep(8.0, 32.0, camDist)) * lerp(0.2, 1.0, angleAtten) * RainCover * skyVisibility;
            nx += (sin(wp.x * 7.3 + TimeSeconds * 4.1) * cos(wp.y * 8.7 - TimeSeconds * 3.4)) * 0.055 * rainRippleFade;
            nz += (cos(wp.x * 9.1 - TimeSeconds * 3.8) * sin(wp.y * 6.8 + TimeSeconds * 5.4)) * 0.055 * rainRippleFade;
        }
        float3 nVec = float3(nx, 1.0, nz);
        float3 nrm = nVec * rsqrt(dot(nVec, nVec) + 0.00001);

        float ndotv = saturate(dot(nrm, viewDir));
        float f1 = 1.0 - ndotv;
        float f2 = f1 * f1;
        fresnel = f2 * f2;
        float3 refl = reflect(-viewDir, nrm);
        float3 skyRefl = lerp(HorizonColor, ZenithColor, saturate(refl.y * 1.4));
        rgb = lerp(rgb, skyRefl * lerp(0.35, 1.0, skyVisibility), fresnel * 0.52);

        if (SunDirection.y > 0.02 && skyVisibility > 0.1)
        {
            float3 hVec = SunDirection + viewDir;
            float3 halfVec = hVec * rsqrt(dot(hVec, hVec) + 0.00001);
            float s1 = saturate(dot(nrm, halfVec));
            float s2 = s1 * s1;
            float s4 = s2 * s2;
            float s8 = s4 * s4;
            float s16 = s8 * s8;
            float spec = s16 * s16 * s16;
            float glintStrength = (0.35 + EmissiveBoost * 0.65) * skyVisibility * (0.4 + SunHorizonGlow * 0.6);
            rgb += SunGlowColor * spec * glintStrength * 1.15;
        }
        alpha += fresnel * 0.16;
    }

    return float4(lerp(rgb, fogCol, fog), saturate(alpha * tex.a));
}

technique WaterSurface { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMain(); } }
