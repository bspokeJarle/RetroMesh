Texture2D TriangleTexture : register(t0);
Texture2D<float> ShadowMap0 : register(t1);
Texture2D<float> ShadowMap1 : register(t2);
SamplerState TriangleSampler : register(s0);
SamplerComparisonState ShadowSampler : register(s1);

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

cbuffer SceneShadows : register(b1)
{
    float4 ShadowHeader;
    row_major float4x4 ShadowViewProjection[2];
    // x = source light index, y = depth bias, z = normal bias, w = strength.
    float4 ShadowParameters[2];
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
    float3 DepthFadeColor : TEXCOORD6;
    float DepthFadeAmount : TEXCOORD7;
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
    nointerpolation float3 DepthFadeColor : TEXCOORD5;
    nointerpolation float DepthFadeAmount : TEXCOORD6;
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
    output.DepthFadeColor = input.DepthFadeColor;
    output.DepthFadeAmount = input.DepthFadeAmount;
    return output;
}

struct ShadowPixelInput
{
    float4 Position : SV_POSITION;
    float2 Uv : TEXCOORD0;
    float UseTexture : TEXCOORD1;
};

ShadowPixelInput ShadowVS(VertexInput input)
{
    ShadowPixelInput output;
    output.Position = mul(float4(input.ViewPosition, 1.0f), ShadowViewProjection[0]);
    output.Uv = input.Uv;
    output.UseTexture = input.UseTexture;
    return output;
}

void ShadowPS(ShadowPixelInput input)
{
    if (input.UseTexture > 0.5f)
    {
        float alpha = TriangleTexture.Sample(TriangleSampler, input.Uv).a;
        clip(alpha - 0.01f);
    }
}

float SampleShadowSlot(
    int slot,
    float3 viewPosition,
    float3 viewNormal)
{
    float4 parameters = ShadowParameters[slot];
    float3 biasedPosition = viewPosition + normalize(viewNormal) * parameters.z;
    float4 clipPosition = mul(
        float4(biasedPosition, 1.0f),
        ShadowViewProjection[slot]);
    if (clipPosition.w <= 0.00001f)
        return 1.0f;

    float3 projected = clipPosition.xyz / clipPosition.w;
    float2 uv = projected.xy * float2(0.5f, -0.5f) + 0.5f;
    if (uv.x < 0.0f || uv.x > 1.0f || uv.y < 0.0f || uv.y > 1.0f
        || projected.z < 0.0f || projected.z > 1.0f)
    {
        return 1.0f;
    }

    float comparisonDepth = projected.z - parameters.y;
    float visibility = slot == 0
        ? ShadowMap0.SampleCmpLevelZero(ShadowSampler, uv, comparisonDepth)
        : ShadowMap1.SampleCmpLevelZero(ShadowSampler, uv, comparisonDepth);
    return lerp(1.0f, visibility, saturate(parameters.w));
}

float CalculateShadow(
    int lightIndex,
    float3 viewPosition,
    float3 viewNormal)
{
    int count = min((int)ShadowHeader.x, 2);
    [unroll]
    for (int slot = 0; slot < 2; slot++)
    {
        if (slot < count && (int)ShadowParameters[slot].x == lightIndex)
            return SampleShadowSlot(slot, viewPosition, viewNormal);
    }
    return 1.0f;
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
        float shadow = CalculateShadow(index, viewPosition, normal);
        result += lightColor * intensity * attenuation * diffuse * shadow;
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
    baseColor.rgb = lerp(baseColor.rgb, input.DepthFadeColor, saturate(input.DepthFadeAmount));
    return baseColor;
}
