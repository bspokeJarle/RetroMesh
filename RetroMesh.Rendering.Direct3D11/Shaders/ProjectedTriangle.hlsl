Texture2D TriangleTexture : register(t0);
SamplerState TriangleSampler : register(s0);

struct SceneLight
{
    float4 PositionAndType;
    float4 DirectionAndRange;
    float4 ColorAndIntensity;
    float4 ConeCosines;
};

cbuffer SceneLighting : register(b0)
{
    float4 LightingHeader;
    SceneLight Lights[8];
};

struct VertexInput
{
    float2 ScreenPosition : POSITION;
    float4 Color : COLOR;
    float2 Uv : TEXCOORD0;
    float Rhw : TEXCOORD1;
    float UseTexture : TEXCOORD2;
    float3 ViewPosition : TEXCOORD3;
    float3 ViewNormal : TEXCOORD4;
    float MaterialMode : TEXCOORD5;
};

struct PixelInput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR;
    float2 Uv : TEXCOORD0;
    float UseTexture : TEXCOORD1;
    float3 ViewPosition : TEXCOORD2;
    float3 ViewNormal : TEXCOORD3;
    nointerpolation float MaterialMode : TEXCOORD4;
};

PixelInput VSMain(VertexInput input)
{
    PixelInput output;
    float safeRhw = max(input.Rhw, 0.000001f);
    float w = 1.0f / safeRhw;
    // Rhw grows as a projected vertex approaches the camera. Convert it to a
    // monotonic 0..1 depth value while preserving the existing clip-space W
    // used for perspective-correct texture interpolation.
    float depth = 1.0f / (1.0f + safeRhw);
    output.Position = float4(input.ScreenPosition * w, depth * w, w);
    output.Color = input.Color;
    output.Uv = input.Uv;
    output.UseTexture = input.UseTexture;
    output.ViewPosition = input.ViewPosition;
    output.ViewNormal = input.ViewNormal;
    output.MaterialMode = input.MaterialMode;
    return output;
}

float3 CalculateLighting(float3 viewPosition, float3 viewNormal)
{
    float3 normal = normalize(viewNormal);
    float3 result = float3(0.0f, 0.0f, 0.0f);
    int count = min((int)LightingHeader.x, 8);
    [loop]
    for (int index = 0; index < count; index++)
    {
        SceneLight light = Lights[index];
        int type = (int)light.PositionAndType.w;
        float intensity = max(light.ColorAndIntensity.w, 0.0f);
        float3 lightColor = light.ColorAndIntensity.rgb;
        if (type == 0)
        {
            result += lightColor * intensity;
            continue;
        }

        float3 toLight;
        float attenuation = 1.0f;
        if (type == 1)
        {
            toLight = normalize(-light.DirectionAndRange.xyz);
        }
        else
        {
            float3 delta = light.PositionAndType.xyz - viewPosition;
            float distanceToLight = length(delta);
            toLight = distanceToLight > 0.0001f ? delta / distanceToLight : normal;
            float range = max(light.DirectionAndRange.w, 0.0001f);
            float rangeFactor = saturate(1.0f - (distanceToLight / range));
            attenuation = rangeFactor * rangeFactor;

            if (type == 3)
            {
                float3 lightToSurface = -toLight;
                float cone = dot(normalize(light.DirectionAndRange.xyz), lightToSurface);
                attenuation *= smoothstep(
                    light.ConeCosines.y,
                    light.ConeCosines.x,
                    cone);
            }
        }

        float diffuse = saturate(dot(normal, toLight));
        result += lightColor * intensity * attenuation * diffuse;
    }
    return max(result, 0.0f);
}

float4 PSMain(PixelInput input) : SV_TARGET
{
    float4 sampled = TriangleTexture.Sample(TriangleSampler, input.Uv);
    if (input.UseTexture > 0.5f)
        clip(sampled.a - 0.01f);
    float4 baseColor = lerp(input.Color, sampled * input.Color, saturate(input.UseTexture));
    if (input.MaterialMode > 0.5f && input.MaterialMode < 1.5f)
        baseColor.rgb *= CalculateLighting(input.ViewPosition, input.ViewNormal);
    else if (input.MaterialMode > 2.5f)
        baseColor.rgb = saturate(baseColor.rgb * 1.15f);
    return baseColor;
}
