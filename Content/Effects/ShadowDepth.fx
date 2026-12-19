#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0_level_9_1
#define PS_PROFILE ps_4_0_level_9_1
#endif

float4x4 LightViewProjection;
float3 ChunkOffset;
float AlphaCutoff;
texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct VSInput { float4 Position : POSITION0; float4 Color : COLOR0; float2 Uv : TEXCOORD0; };
struct VSOutput { float4 Position : SV_POSITION; float2 Uv : TEXCOORD0; float Depth : TEXCOORD1; float Alpha : TEXCOORD2; };

VSOutput VSMain(VSInput input)
{
    VSOutput output;
    float3 worldPos = input.Position.xyz + ChunkOffset;
    output.Position = mul(float4(worldPos, 1.0), LightViewProjection);
    output.Depth = output.Position.z / (abs(output.Position.w) + 1e-5);
    output.Uv = input.Uv;
    if (input.Uv.x >= 1.0)
        output.Uv = input.Uv - floor(input.Uv);
    output.Alpha = input.Color.a;
    return output;
}

float4 PSMain(VSOutput input) : COLOR0
{
    float4 tex = tex2D(TextureSampler, input.Uv);
    clip(tex.a * input.Alpha - AlphaCutoff);
    return float4(input.Depth, 0.0, 0.0, 1.0);
}

technique ShadowDepth { pass P0 { VertexShader = compile VS_PROFILE VSMain(); PixelShader = compile PS_PROFILE PSMain(); } }
