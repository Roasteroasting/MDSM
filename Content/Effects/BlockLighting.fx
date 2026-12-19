#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float4x4 ViewProjection;
float4x4 LightViewProjection;
float3 ChunkOffset;
float3 CameraPosition;
float Daylight;
float Brightness;
float3 FogColor;
float WaterFog;
float FogStart;
float FogEnd;
float AlphaCutoff;

float ShadowStrength;
float ShadowTexelSize;
float ShadowPcfMode;
float3 ShadowSunDirection;

float3 SunDirection;
float3 HorizonColor;
float3 ZenithColor;
float3 SunGlowColor;
float SunHorizonGlow;
float AtmosphereFog;
float RainCover;
float SnowCover;
float TimeSeconds;
float2 WorldOriginOffset;

float EmissiveBoost;
float PsxVertexSnap;
float AspectRatio;

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

texture ShadowMap;
sampler ShadowSampler = sampler_state { Texture = <ShadowMap>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct VSInput { float4 Position : POSITION0; float4 Color : COLOR0; float2 Uv : TEXCOORD0; };
struct VSOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
    float Distance : TEXCOORD1;
    float CornerLight : TEXCOORD2;
    float4 Tint : TEXCOORD3;
    float3 WorldPos : TEXCOORD4;
    float2 LightLevels : TEXCOORD5;
};

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    float3 worldPos = input.Position.xyz + ChunkOffset;
    output.WorldPos = worldPos;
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

    // Perspective clip W is positive eye-space depth for legacy mode.
    // Atmosphere mode uses true radial distance to prevent fog popping when rotating.
    float3 camDelta = worldPos - CameraPosition;
    float radialDist = sqrt(dot(camDelta, camDelta) + 0.00001);
    output.Distance = AtmosphereFog > 0.5 ? radialDist : output.Position.w;
    output.Color = input.Color;
    output.Uv = input.Uv;
    output.Tint = float4(1, 1, 1, 0);
    if (input.Uv.x >= 1)
    {
        // RGB565 occupies the integer portion, outside the actual atlas UV.
        // packed.y >= 32 selects luminance-based foliage recoloring (e.g. snowy biome leaves).
        float2 packed = floor(input.Uv);
        float red = floor((packed.x - 1) / 64);
        float recolor = step(32, packed.y);
        float blue = packed.y - recolor * 32;
        output.Tint = float4(red / 31, (packed.x - 1 - red * 64) / 63, blue / 31, recolor);
        output.Uv = input.Uv - packed;
    }

    output.CornerLight = -1;
    float sky = floor(input.Color.g * 255 + 0.5);
    float block = floor(input.Color.b * 255 + 0.5);
    // Smooth mesh vertices carry quarter light levels, marked by the otherwise
    // unused block-light byte range 64..120. Flat encoding/fragment math stays intact.
    if (input.Color.b > 63.5 / 255)
    {
        float blockByte = block;
        sky = sky * 0.25;
        block = (blockByte - 64) * 0.25;
        float level = max(block, max(0, sky - (14 - floor(Daylight + 0.00001))));
        float minimum = 0.025 + 0.12 * Brightness;
        output.CornerLight = input.Color.r * (minimum + (1 - minimum) * pow(saturate(level / 14), 1.7));
    }
    output.LightLevels = float2(sky, block);
    return output;
}

float SampleShadow(float3 worldPos, float3 sunDir)
{
    // Scale world-space derivatives up so lenSq never underflows below float precision / 0.00001 at view distance.
    float3 crossN = cross(ddx(worldPos) * 1024.0, ddy(worldPos) * 1024.0);
    float lenSq = dot(crossN, crossN);
    float3 biasedPos = worldPos;
    float ndotl = 1.0;
    float ndotlFade = 1.0;
    float texScale = ShadowTexelSize * 2048.0;
    if (lenSq > 0.00001)
    {
        float3 nrm = crossN * rsqrt(lenSq + 0.00001);
        if (dot(nrm, CameraPosition - worldPos) < 0.0) nrm = -nrm;
        float rawNdotL = dot(nrm, sunDir);
        ndotlFade = smoothstep(0.06, 0.24, rawNdotL);
        if (ndotlFade <= 0.001) return 0.0;
        ndotl = saturate(rawNdotL);
        float normalBias = (0.045 + 0.075 * (1.0 - ndotl)) * texScale;
        biasedPos += nrm * normalBias;
    }

    float4 lightClip = mul(float4(biasedPos, 1.0), LightViewProjection);
    float invW = 1.0 / (abs(lightClip.w) + 1e-5);
    float2 uv = lightClip.xy * invW * float2(0.5, -0.5) + 0.5;
    float depth = lightClip.z * invW;

    if (uv.x <= 0.0 || uv.x >= 1.0 || uv.y <= 0.0 || uv.y >= 1.0 || depth <= 0.0 || depth >= 1.0)
        return 0.0;

    float2 radial = (uv - 0.5) * 2.0;
    float radialDist = sqrt(dot(radial, radial) + 0.00001);
    float edgeFade = 1.0 - smoothstep(0.68, 0.98, radialDist);
    if (edgeFade <= 0.001) return 0.0;

    float slope = min(sqrt(saturate(1.0 - ndotl * ndotl) + 0.00001) / (ndotl + 0.15), 3.5);
    float bias = (0.0009 + 0.0012 * slope) * texScale;
    float occluded = 0.0;

    if (ShadowPcfMode > 0.5)
    {
        // Temporally stable 12-tap Poisson disk PCF (~1.85 texel radius) for smooth edges without stair-stepping.
        float r = ShadowTexelSize * 1.85;
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.326212, -0.405810) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.840144, -0.073580) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.695914,  0.457137) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.203345,  0.620716) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.962340, -0.194983) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.473434, -0.480026) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.519456,  0.767022) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.185461, -0.893124) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.507431,  0.064425) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.896420,  0.412458) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.321940, -0.932615) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.791559, -0.597710) * r, 0.0, 0.0)).r + bias, depth);
        occluded *= (1.0 / 12.0);
    }
    else
    {
        // Fast 4-tap rotated diamond Poisson disk (~1.25 texel radius).
        float r = ShadowTexelSize * 1.25;
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.35, -0.85) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.85, -0.35) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2( 0.35,  0.85) * r, 0.0, 0.0)).r + bias, depth);
        occluded += step(tex2Dlod(ShadowSampler, float4(uv + float2(-0.85,  0.35) * r, 0.0, 0.0)).r + bias, depth);
        occluded *= 0.25;
    }

    return occluded * edgeFade * ndotlFade;
}

float4 PSMain(VSOutput input) : COLOR0
{
    float4 tex = tex2D(TextureSampler, input.Uv);
    clip(tex.a * input.Color.a - AlphaCutoff);
    float3 baseTex = tex.rgb;
    if (input.Tint.a > 0.5)
    {
        float value = saturate(0.72 + max(tex.r, max(tex.g, tex.b)) * 0.42);
        baseTex = lerp(tex.rgb, input.Tint.rgb * value, 0.94);
    }
    else
        baseTex *= input.Tint.rgb;

    float skyLevel;
    float blockLevel;
    float3 rgb;
    if (input.CornerLight >= 0)
    {
        skyLevel = input.LightLevels.x;
        blockLevel = input.LightLevels.y;
        rgb = baseTex * input.CornerLight;
    }
    else
    {
        skyLevel = floor(input.Color.g * 255 + 0.5);
        blockLevel = floor(input.Color.b * 255 + 0.5);
        float level = max(blockLevel, max(0, skyLevel - (14 - floor(Daylight + 0.00001))));
        float minimum = 0.025 + 0.12 * Brightness;
        float light = minimum + (1 - minimum) * pow(saturate(level / 14), 1.7);
        rgb = baseTex * input.Color.r * light;
    }

    if (ShadowStrength > 0.001)
    {
        float skyLit = max(0.0, skyLevel - (14.0 - floor(Daylight + 0.00001)));
        // Fade shadow strength on already-darkened voxel light under tree canopies to prevent double-darkening.
        float sunExposure = smoothstep(8.5, 14.0, skyLit);
        float blockProtect = 1.0 - saturate(blockLevel / 13.0);
        float shadowMask = sunExposure * blockProtect * ShadowStrength;
        if (shadowMask > 0.001)
        {
            float shadowFactor = SampleShadow(input.WorldPos, ShadowSunDirection);
            float shadowAmt = shadowFactor * shadowMask;
            float3 shadowColor = lerp(float3(1.0, 1.0, 1.0), float3(0.64, 0.70, 0.80), shadowAmt);
            rgb *= shadowColor;
        }
    }

    if (RainCover > 0.001)
    {
        float skyLit = max(0.0, skyLevel - (14.0 - floor(Daylight + 0.00001)));
        // Protect warm block-lit emissives, torches, lava, and cozy interiors from overcast gloom.
        float blockProtect = 1.0 - smoothstep(4.0, 12.0, blockLevel);
        float outdoorDayMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * RainCover;
        float rainLuma = dot(rgb, float3(0.299, 0.587, 0.114));
        rgb = lerp(rgb, float3(rainLuma, rainLuma, rainLuma), outdoorDayMask * 0.30);
        rgb *= lerp(float3(1.0, 1.0, 1.0), float3(0.76, 0.81, 0.88), outdoorDayMask);

        // Pixelated (16x16 block-texel-snapped) patchy puddles on strictly sky-exposed flat top faces only.
        float3 rainCross = cross(ddx(input.WorldPos) * 1024.0, ddy(input.WorldPos) * 1024.0);
        float rainLenSq = dot(rainCross, rainCross);
        if (rainLenSq > 0.00001)
        {
            float3 nrm = rainCross * rsqrt(rainLenSq + 0.00001);
            float3 toCam = CameraPosition - input.WorldPos;
            float camDist = sqrt(dot(toCam, toCam) + 0.00001);
            float3 viewDir = toCam / camDist;
            if (dot(nrm, viewDir) < 0.0) nrm = -nrm;
            float isFlatTop = step(0.92, nrm.y);
            // BlockLighting.Maximum == 14: requiring ~13.65..13.95 guarantees overhangs, canopies, roofs & caves stay dry.
            float openSky = smoothstep(13.65, 13.95, skyLevel);
            float dryNearEmissive = 1.0 - smoothstep(10.0, 13.5, blockLevel);
            float notSnowLeaves = 1.0 - step(0.5, input.Tint.a);
            float puddleDistFade = 1.0 - smoothstep(24.0, 48.0, camDist);
            float puddleMask = isFlatTop * openSky * dryNearEmissive * notSnowLeaves * puddleDistFade * RainCover;
            if (puddleMask > 0.001)
            {
                float2 texelXZ = (floor((input.WorldPos.xz + WorldOriginOffset) * 16.0) + 0.5) * 0.0625;
                float yPhase = floor(input.WorldPos.y + 0.5) * 1.37;
                float px = texelXZ.x;
                float pz = texelXZ.y;
                float4 p1 = float4(
                    px * 1.178097 + pz * 0.785398 + 0.7 + yPhase,
                    px * 1.570796 - pz * 1.963495 + 2.1 - yPhase * 0.6,
                    px * 2.748894 + pz * 2.356194 + 1.3 + yPhase * 0.4,
                    px * 4.319690 - pz * 3.534292 + 3.4);
                float4 s1 = sin(p1);
                float4 p2 = float4(
                    px * 1.963495 + pz * 3.141593 + 1.970796 - yPhase * 0.5,
                    px * 5.105088 - pz * 5.497787 + 4.270796,
                    px * 0.785398 - pz * 0.392699 + 1.1 + yPhase * 0.3,
                    px * 0.392699 + pz * 0.785398 + 2.070796);
                float4 s2 = sin(p2);
                float detail = dot(s1, float4(0.30, 0.28, 0.22, 0.14)) + dot(s2.xy, float2(0.20, 0.12));
                float macro = 0.5 + 0.5 * s2.z * s2.w;
                float puddleField = detail * (0.55 + 0.45 * macro);
                float dampRim = smoothstep(0.35, 0.43, puddleField);
                float puddleCore = smoothstep(0.42, 0.50, puddleField);
                // Dark, rich wet surface when viewed from above (no pale/milky tint looking down).
                rgb *= lerp(1.0, 0.76, dampRim * puddleMask);
                rgb *= lerp(1.0, 0.88, puddleCore * puddleMask);
                // Grazing-angle Fresnel sky reflection + subtle 16x16 pixelated animated ripple shimmer in puddle cores.
                float f1 = 1.0 - saturate(viewDir.y);
                float f2 = f1 * f1;
                float fresnel = f2 * f2;
                float tAnim = TimeSeconds * 3.2;
                float2 rWaves = sin(float2(
                    px * 19.634954 + pz * 14.137167 + tAnim,
                    px * 15.707963 - pz * 21.991149 - tAnim * 1.15 + 1.570796));
                float ripple = rWaves.x * rWaves.y;
                float shimmer = smoothstep(0.45, 0.88, ripple);
                float reflStrength = saturate(fresnel * 0.68 * (0.86 + 0.28 * ripple) + shimmer * (0.045 + 0.12 * f2));
                float3 puddleSkyCol = lerp(HorizonColor, ZenithColor, 0.22) * (0.42 + 0.58 * saturate(skyLit / 14.0)) * 1.10;
                rgb = lerp(rgb, puddleSkyCol, puddleCore * puddleMask * reflStrength);
            }
        }
    }

    if (SnowCover > 0.001)
    {
        float skyLit = max(0.0, skyLevel - (14.0 - floor(Daylight + 0.00001)));
        float blockProtect = 1.0 - smoothstep(4.0, 12.0, blockLevel);
        float outdoorSnowMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * SnowCover;
        float snowLuma = dot(rgb, float3(0.299, 0.587, 0.114));
        rgb = lerp(rgb, float3(snowLuma, snowLuma, snowLuma), outdoorSnowMask * 0.14);
        rgb *= lerp(float3(1.0, 1.0, 1.0), float3(0.88, 0.94, 1.03), outdoorSnowMask);
        rgb += float3(0.022, 0.034, 0.050) * outdoorSnowMask * saturate(skyLit / 14.0);
    }

    if (EmissiveBoost > 0.001)
    {
        float luma = dot(tex.rgb, float3(0.299, 0.587, 0.114));
        float strongLight = saturate((blockLevel - 13.2) / 0.8);
        float warmGlow = saturate((tex.r - tex.b) * 1.8) * saturate((luma - 0.52) * 3.0) * saturate((blockLevel - 8.0) / 5.0);
        float emissive = max(strongLight * saturate(luma * 1.25), warmGlow);
        rgb *= (1.0 + emissive * EmissiveBoost);
    }

    float fog;
    float3 fogCol = FogColor;
    if (WaterFog > 0.5)
    {
        fog = 1 - exp(-max(0, input.Distance) * 0.1);
    }
    else if (AtmosphereFog > 0.5)
    {
        float fogT = saturate((input.Distance - FogStart) / (abs(FogEnd - FogStart) + 0.001));
        fog = fogT * fogT * (3.0 - 2.0 * fogT);
        float3 toFrag = input.WorldPos - CameraPosition;
        float distInv = rsqrt(dot(toFrag, toFrag) + 0.00001);
        float3 dir = toFrag * distInv;
        float up = saturate(dir.y * 0.8 + 0.15);
        fogCol = lerp(HorizonColor, ZenithColor, up * up * lerp(0.55, 0.14, saturate(RainCover + SnowCover)));
        if (SunHorizonGlow > 0.001)
        {
            float sunDot = saturate(dot(dir, SunDirection));
            float s2 = sunDot * sunDot;
            float scatter = s2 * s2 * sunDot * SunHorizonGlow * 0.55;
            fogCol += SunGlowColor * scatter;
        }
    }
    else
    {
        fog = saturate((input.Distance - FogStart) / (abs(FogEnd - FogStart) + 0.001));
    }

    return float4(lerp(rgb, fogCol, fog), tex.a * input.Color.a);
}

technique BlockLighting { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMain(); } }
