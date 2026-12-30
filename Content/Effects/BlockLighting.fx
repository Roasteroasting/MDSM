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
float OutdoorTintStrength;
float OutdoorDesat;
float3 OutdoorTint;
float3 OutdoorLift;
float3 ShadowTint;
float SnowSparkle;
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
        // packed.y mode = floor(packed.y / 32):
        //   bits 0..1 (tintMode = mode & 3):
        //     0 = multiply tint
        //     1 = 94% luminance-based foliage recolor (snowy leaves, autumn, nuclear winter)
        //     2 = 26% subtle hoarfrost blend (snowy conifer side/bottom)
        //     3 = 38% stronger hoarfrost blend (snowy conifer top +Y)
        //   bit 2 (+4, i.e. +128 in packed.y): noPuddle flag (leaves, foliage, cacti, IceFlats grass)
        float2 packed = floor(input.Uv);
        float red = floor((packed.x - 1) / 64);
        float mode = floor(packed.y / 32);
        float blue = packed.y - mode * 32;
        output.Tint = float4(red / 31, (packed.x - 1 - red * 64) / 63, blue / 31, mode);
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
        output.CornerLight = input.Color.r * (minimum + (1 - minimum) * pow(max(saturate(level / 14), 0.00001), 1.7));
    }
    output.LightLevels = float2(sky, block);
    return output;
}

float SampleShadow(float3 worldPos, float3 sunDir, float3 crossN, float lenSq)
{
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

float Hash21(float2 p)
{
    p = frac(p * 0.00390625) * 256.0 + float2(17.31, 43.17);
    float3 p3 = float3(frac(p.x * 0.1031), frac(p.y * 0.1030), frac(p.x * 0.0973 + p.y * 0.1137));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float ValueNoise2D(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = Hash21(i);
    float b = Hash21(i + float2(1.0, 0.0));
    float c = Hash21(i + float2(0.0, 1.0));
    float d = Hash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float4 PSMain(VSOutput input) : COLOR0
{
    // Compute screen-space geometric normal derivatives once before clip() and divergent branches.
    // Scale world-space derivatives up so lenSq never underflows below float precision / 0.00001 at view distance.
    float3 dPosX = ddx(input.WorldPos) * 1024.0;
    float3 dPosY = ddy(input.WorldPos) * 1024.0;
    float3 faceCross = cross(dPosX, dPosY);
    float faceLenSq = dot(faceCross, faceCross);

    float4 tex = tex2D(TextureSampler, input.Uv);
    clip(tex.a * input.Color.a - AlphaCutoff);
    float3 baseTex = tex.rgb;
    float noPuddle = step(3.5, input.Tint.a);
    float tintMode = input.Tint.a - noPuddle * 4.0;
    if (tintMode > 0.5)
    {
        if (tintMode < 1.5)
        {
            float texMax = max(tex.r, max(tex.g, tex.b));
            float value = texMax * 1.66;
            baseTex = lerp(tex.rgb, saturate(input.Tint.rgb * value), 0.94);
        }
        else
        {
            float frost = tintMode > 2.5 ? 0.38 : 0.26;
            float luma = dot(tex.rgb, float3(0.299, 0.587, 0.114));
            float frostLift = saturate(0.78 + luma * 0.34);
            baseTex = lerp(tex.rgb, input.Tint.rgb * frostLift, frost);
        }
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
        float light = minimum + (1 - minimum) * pow(max(saturate(level / 14), 0.00001), 1.7);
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
            float shadowFactor = SampleShadow(input.WorldPos, ShadowSunDirection, faceCross, faceLenSq);
            float shadowAmt = shadowFactor * shadowMask;
            float3 shadowColor = lerp(float3(1.0, 1.0, 1.0), ShadowTint, shadowAmt);
            rgb *= shadowColor;
        }
    }

    if (OutdoorTintStrength > 0.001)
    {
        float skyLit = max(0.0, skyLevel - (14.0 - floor(Daylight + 0.00001)));
        // Protect warm block-lit emissives, torches, lava, and cozy interiors from seasonal/overcast gloom.
        float blockProtect = 1.0 - smoothstep(4.0, 12.0, blockLevel);
        float outdoorMask = smoothstep(2.0, 13.5, skyLit) * blockProtect * OutdoorTintStrength;
        float outLuma = dot(rgb, float3(0.299, 0.587, 0.114));
        rgb = lerp(rgb, float3(outLuma, outLuma, outLuma), outdoorMask * OutdoorDesat);
        rgb *= lerp(float3(1.0, 1.0, 1.0), OutdoorTint, outdoorMask);
        rgb += OutdoorLift * outdoorMask * saturate(skyLit / 14.0);
    }

    if (SnowSparkle > 0.001)
    {
        float3 spNrm = faceCross * rsqrt(faceLenSq + 0.00001);
        float3 toCamS = CameraPosition - input.WorldPos;
        float camDistS = sqrt(dot(toCamS, toCamS) + 0.00001);
        float3 vDirS = toCamS / camDistS;
        if (dot(spNrm, vDirS) < 0.0) spNrm = -spNrm;
        float isTopFace = step(0.5, spNrm.y) * step(0.00001, faceLenSq);

        float maxC = max(baseTex.r, max(baseTex.g, baseTex.b));
        float minC = min(baseTex.r, min(baseTex.g, baseTex.b));
        float isSnowSurf = isTopFace * step(0.76, maxC) * step(maxC - minC, 0.16) * step(13.5, skyLevel) * (1.0 - step(0.5, input.Tint.a)) * step(0.25, AlphaCutoff);
        float spFade = (1.0 - smoothstep(10.0, 26.0, camDistS)) * isSnowSurf * SnowSparkle;
        if (spFade > 0.001)
        {
            float2 tCell = floor((input.WorldPos.xz + WorldOriginOffset) * 16.0);
            float2 tWrap = frac(tCell * 0.015625) * 64.0 + floor(input.WorldPos.y + 0.5) * 0.37;
            float2 spH = frac(tWrap * float2(0.1031, 0.1030));
            spH += dot(spH, spH.yx + 33.33);
            float h1 = frac((spH.x + spH.y) * spH.x);
            float h2 = frac(h1 * 17.13 + 0.27);
            float viewFlash = frac(h2 + dot(vDirS.xz, float2(2.4, 3.1)) + vDirS.y * 1.9);
            float glint = step(0.92, h1) * step(0.82, viewFlash);
            rgb += float3(0.55, 0.72, 0.86) * glint * spFade;
        }
    }

    if (RainCover > 0.001)
    {
        float skyLit = max(0.0, skyLevel - (14.0 - floor(Daylight + 0.00001)));
        // Pixelated (16x16 block-texel-snapped) patchy puddles on strictly sky-exposed flat top faces only.
        if (faceLenSq > 0.00001)
        {
            float3 nrm = faceCross * rsqrt(faceLenSq + 0.00001);
            float3 toCam = CameraPosition - input.WorldPos;
            float camDist = sqrt(dot(toCam, toCam) + 0.00001);
            float3 viewDir = toCam / camDist;
            if (dot(nrm, viewDir) < 0.0) nrm = -nrm;
            float isFlatTop = step(0.92, nrm.y);
            // BlockLighting.Maximum == 14: requiring ~13.65..13.95 guarantees overhangs, canopies, roofs & caves stay dry.
            float openSky = smoothstep(13.65, 13.95, skyLevel);
            float dryNearEmissive = 1.0 - smoothstep(10.0, 13.5, blockLevel);
            // Exclude leaves/foliage/IceFlats grass (noPuddle bit) and translucent Ice pass (AlphaCutoff < 0.25).
            float notSnowLeavesOrIce = (1.0 - noPuddle) * step(0.25, AlphaCutoff);
            float puddleDistFade = 1.0 - smoothstep(28.0, 56.0, camDist);
            float puddleMask = isFlatTop * openSky * dryNearEmissive * notSnowLeavesOrIce * puddleDistFade * RainCover;
            if (puddleMask > 0.001)
            {
                float2 texelXZ = (floor((input.WorldPos.xz + WorldOriginOffset) * 16.0) + 0.5) * 0.0625;
                float yLayer = floor(input.WorldPos.y + 0.5);
                float2 p = texelXZ + float2(yLayer * 19.3, yLayer * 11.7);
                float nMacro = ValueNoise2D(float2(p.x * 0.16 - p.y * 0.09, p.x * 0.09 + p.y * 0.16));
                float nDetail = ValueNoise2D(float2(p.x * 0.70 + p.y * 0.35 + nMacro * 1.05, -p.x * 0.35 + p.y * 0.70 - nMacro * 0.85));
                float puddleField = nMacro * (0.20 + 0.80 * nDetail);
                float isPuddle = step(0.44, puddleField);
                float isRim = step(0.40, puddleField) * (1.0 - isPuddle);
                // Crisp ~1-texel darkened damp rim outside the puddle edge.
                rgb *= lerp(1.0, 0.76, isRim * puddleMask);
                if (isPuddle > 0.5)
                {
                    float baseLuma = dot(rgb, float3(0.299, 0.587, 0.114));
                    float skyFactor = saturate(skyLit / 14.0);
                    float3 flatBase = lerp(rgb, float3(baseLuma, baseLuma, baseLuma), 0.42);
                    flatBase = lerp(float3(0.20, 0.25, 0.31) * (0.38 + 0.62 * skyFactor), flatBase, 0.48);
                    float3 waterTint = flatBase * float3(0.74, 0.85, 0.98);
                    // Clean Fresnel sky reflection (subtle from above so never milky, strong at grazing angles).
                    float f1 = 1.0 - saturate(viewDir.y);
                    float f2 = f1 * f1;
                    float fresnel = f2 * f2;
                    float refl = saturate(0.11 + fresnel * 0.58);
                    float3 puddleSkyCol = lerp(HorizonColor, ZenithColor, 0.28) * (0.38 + 0.62 * skyFactor) * 1.06;
                    float3 puddleCol = lerp(waterTint, puddleSkyCol, refl);
                    // Tiny crisp animated 1-2px expanding square ripple rings snapped to 16x16 texels (Far-Lands-safe hash).
                    float2 cell = floor(texelXZ);
                    float2 cellWrap = frac(cell * 0.015625) * 64.0;
                    float2 hp = frac(cellWrap * float2(0.1031, 0.1030));
                    hp += dot(hp, hp.yx + 33.33);
                    float cHash = frac((hp.x + hp.y) * hp.x);
                    float cHash2 = frac(cHash * 19.37 + 0.31);
                    float phase = frac(TimeSeconds * 0.75 + cHash);
                    float2 rCenter = cell + (floor(float2(cHash, cHash2) * 10.0) + 3.5) * 0.0625;
                    float2 dCell = abs(texelXZ - rCenter);
                    float cheb = max(dCell.x, dCell.y);
                    float radius = (1.0 + floor(phase * 3.0)) * 0.0625;
                    float onRing = step(abs(cheb - radius), 0.032) * step(phase, 0.62);
                    float ringFade = 1.0 - phase * 1.45;
                    puddleCol = lerp(puddleCol, puddleSkyCol * 1.24 + float3(0.05, 0.07, 0.09), saturate(onRing * ringFade * 0.65));
                    rgb = lerp(rgb, puddleCol, puddleMask);
                }
            }
        }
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
