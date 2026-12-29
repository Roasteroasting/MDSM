#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float2 TexelSize;
float2 TargetResolution;
float BloomThreshold;
float BloomKnee;
float BloomStrength;
float Exposure;
float EnableTonemap;
float PsxColorLevels;
float DepthHeatIntensity;

texture SceneTexture;
sampler SceneSampler = sampler_state { Texture = <SceneTexture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

texture BloomTexture;
sampler BloomSampler = sampler_state { Texture = <BloomTexture>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; AddressU = Clamp; AddressV = Clamp; };

struct VSInput { float4 Position : POSITION0; float2 Uv : TEXCOORD0; };
struct VSOutput { float4 Position : SV_POSITION; float2 Uv : TEXCOORD0; };

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    output.Position = input.Position;
    output.Uv = input.Uv;
    return output;
}

float3 ExtractThreshold(float3 c)
{
    float br = max(c.r, max(c.g, c.b));
    float soft = clamp(br - BloomThreshold + BloomKnee, 0.0, 2.0 * BloomKnee);
    soft = (soft * soft) / (4.0 * abs(BloomKnee) + 0.0004);
    float contribution = max(soft, br - BloomThreshold) / (br + 0.0001);
    return c * saturate(contribution);
}

float4 PSBloomExtract(VSOutput input) : COLOR0
{
    float2 o = TexelSize * 0.5;
    float3 s0 = tex2D(BloomSampler, input.Uv + float2(-o.x, -o.y)).rgb;
    float3 s1 = tex2D(BloomSampler, input.Uv + float2(o.x, -o.y)).rgb;
    float3 s2 = tex2D(BloomSampler, input.Uv + float2(-o.x, o.y)).rgb;
    float3 s3 = tex2D(BloomSampler, input.Uv + float2(o.x, o.y)).rgb;
    float3 avg = (s0 + s1 + s2 + s3) * 0.25;
    return float4(ExtractThreshold(avg), 1.0);
}

float4 BlurPass(float2 uv, float2 dir)
{
    float2 off1 = dir * 1.3846153846;
    float2 off2 = dir * 3.2307692308;
    float3 col = tex2D(BloomSampler, uv).rgb * 0.2270270270;
    col += tex2D(BloomSampler, uv + off1).rgb * 0.3162162162;
    col += tex2D(BloomSampler, uv - off1).rgb * 0.3162162162;
    col += tex2D(BloomSampler, uv + off2).rgb * 0.0702702703;
    col += tex2D(BloomSampler, uv - off2).rgb * 0.0702702703;
    return float4(col, 1.0);
}

float4 PSBloomBlurH(VSOutput input) : COLOR0
{
    return BlurPass(input.Uv, float2(TexelSize.x, 0.0));
}

float4 PSBloomBlurV(VSOutput input) : COLOR0
{
    return BlurPass(input.Uv, float2(0.0, TexelSize.y));
}

float3 AcesFilm(float3 x)
{
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
}

float Bayer4x4(float2 pos)
{
    float x = floor(fmod(pos.x, 4.0));
    float y = floor(fmod(pos.y, 4.0));
    // Branchless 4x4 ordered Bayer matrix matching [[0,8,2,10],[12,4,14,6],[3,11,1,9],[15,7,13,5]] / 16.
    float x0 = frac(x * 0.5) * 2.0;
    float x1 = floor(x * 0.5);
    float y0 = frac(y * 0.5) * 2.0;
    float y1 = floor(y * 0.5);
    float value = abs(x0 - y0) * 8.0 + y0 * 4.0 + abs(x1 - y1) * 2.0 + y1;
    return (value / 16.0) - 0.5;
}

float4 PSComposite(VSOutput input) : COLOR0
{
    float3 scene = tex2D(SceneSampler, input.Uv).rgb;
    float3 col = scene;

    if (EnableTonemap > 0.5)
    {
        float3 bloom = tex2D(BloomSampler, input.Uv).rgb;
        col = max(scene + bloom * BloomStrength, 0.0);
        // Convert to linear, apply exposure & ACES filmic curve, return to sRGB.
        float3 lin = pow(max(col, 0.00001), 2.2) * Exposure;
        float3 mapped = AcesFilm(lin);
        col = pow(max(saturate(mapped), 0.00001), 1.0 / 2.2);
    }

    if (DepthHeatIntensity > 0.001)
    {
        float2 centered = input.Uv - 0.5;
        float r2 = dot(centered, centered) * 4.0;
        float vig = saturate((r2 - 0.22) * 0.85);
        float3 heatTint = float3(1.0, 0.34, 0.08);
        float3 rimTint = float3(0.95, 0.20, 0.04);
        col = lerp(col, col * float3(1.08, 0.86, 0.72) + heatTint * 0.06, DepthHeatIntensity * 0.52);
        col = lerp(col, rimTint * 0.85 + col * float3(1.0, 0.55, 0.35), vig * DepthHeatIntensity * 0.48);
    }

    if (PsxColorLevels > 0.5)
    {
        float levels = lerp(1.0, PsxColorLevels, step(0.5, PsxColorLevels));
        float dither = Bayer4x4(floor(input.Uv * TargetResolution));
        col = saturate(col + dither / levels);
        col = floor(col * levels + 0.5) / levels;
    }

    return float4(saturate(col), 1.0);
}

technique BloomExtract { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSBloomExtract(); } }
technique BloomBlurH { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSBloomBlurH(); } }
technique BloomBlurV { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSBloomBlurV(); } }
technique Composite { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSComposite(); } }
