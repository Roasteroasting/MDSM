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
    float index = x + y * 4.0;
    // 4x4 ordered Bayer matrix encoded via arithmetic for ps_3_0 without int bitwise ops.
    float value = 0.0;
    if (index == 0.0) value = 0.0;
    else if (index == 1.0) value = 8.0;
    else if (index == 2.0) value = 2.0;
    else if (index == 3.0) value = 10.0;
    else if (index == 4.0) value = 12.0;
    else if (index == 5.0) value = 4.0;
    else if (index == 6.0) value = 14.0;
    else if (index == 7.0) value = 6.0;
    else if (index == 8.0) value = 3.0;
    else if (index == 9.0) value = 11.0;
    else if (index == 10.0) value = 1.0;
    else if (index == 11.0) value = 9.0;
    else if (index == 12.0) value = 15.0;
    else if (index == 13.0) value = 7.0;
    else if (index == 14.0) value = 13.0;
    else value = 5.0;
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
