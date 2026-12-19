#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float4x4 RotationViewProjection;
float3 ZenithColor;
float3 HorizonColor;
float3 GroundColor;
float3 SunDirection;
float3 SunGlowColor;
float SunHorizonGlow;
float StarVisibility;
float SnowCover;
float3 OvercastSunColor;

struct VSInput { float4 Position : POSITION0; };
struct VSOutput { float4 Position : SV_POSITION; float3 Direction : TEXCOORD0; };

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    output.Direction = input.Position.xyz;
    float4 pos = mul(float4(input.Position.xyz, 1.0), RotationViewProjection);
    // Keep sky dome right at the far plane.
    output.Position = pos.xyww;
    return output;
}

float Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float4 PSMain(VSOutput input) : COLOR0
{
    float3 d = input.Direction * rsqrt(dot(input.Direction, input.Direction) + 0.00001);
    float up = saturate(d.y);
    float down = saturate(-d.y);

    float3 col;
    if (d.y >= 0.0)
    {
        float skyPow = lerp(0.55, 0.95, SnowCover);
        float t = pow(max(up, 0.00001), skyPow);
        col = lerp(HorizonColor, ZenithColor, t);
    }
    else
    {
        float t = saturate(down * 2.4);
        col = lerp(HorizonColor, GroundColor, t);
    }

    if (SnowCover > 0.001 && SunDirection.y > 0.04)
    {
        float sDot = saturate(dot(d, SunDirection));
        float s2 = sDot * sDot;
        float diffusedSun = s2 * s2 * 0.07 * SnowCover * saturate(SunDirection.y * 2.5);
        col += OvercastSunColor * diffusedSun;
    }

    if (SunHorizonGlow > 0.001)
    {
        float sunDot = saturate(dot(d, SunDirection));
        float s2 = sunDot * sunDot;
        float s4 = s2 * s2;
        float wideGlow = s4 * sunDot * 0.42;
        float s8 = s4 * s4;
        float s16 = s8 * s8;
        float tightGlow = s16 * s16 * s4 * 0.55;
        col += SunGlowColor * (wideGlow + tightGlow) * SunHorizonGlow;
    }

    if (StarVisibility > 0.01 && d.y > 0.04)
    {
        float safeDenom = lerp(1.0, d.y + 0.18, step(0.04, d.y));
        float2 skyUv = (d.xz / safeDenom) * 14.0;
        float2 cell = floor(skyUv);
        float2 f = frac(skyUv) - 0.5;
        float rnd = Hash21(cell);
        if (rnd > 0.968)
        {
            float dist = max(abs(f.x), abs(f.y));
            float star = step(dist, 0.14) * (0.55 + 0.45 * frac(rnd * 37.3));
            float fade = smoothstep(0.04, 0.25, d.y);
            col += float3(0.90, 0.94, 1.0) * star * fade * StarVisibility;
        }
    }

    return float4(col, 1.0);
}

technique SkyAtmosphere { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMain(); } }
