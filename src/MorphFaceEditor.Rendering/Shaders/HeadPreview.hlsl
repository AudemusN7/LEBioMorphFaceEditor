cbuffer SceneConstants : register(b0)
{
    row_major float4x4 WorldViewProjection;
    row_major float4x4 View;
    float4 CameraPosition;
    float4 KeyLightDirection;
};

cbuffer ViewportConstants : register(b1)
{
    float4 ViewportColor;
};

cbuffer ShadowConstants : register(b5)
{
    row_major float4x4 LightViewProjection;
    // Enabled, texel size, comparison-depth bias, world-space normal bias.
    float4 ShadowParameters;
    // World filter radius mapped to UV, maximum slope correction in light depth.
    float4 ShadowFilterParameters;
};
Texture2D<float> KeyShadowTexture : register(t17);

float ShadowTexelVisibility(int2 pixel, float2 tapUv, float receiverDepth,
    float2 depthGradient, float wideAllowance)
{
    int mapSize = (int)round(1 / ShadowParameters.y);
    if (any(pixel < 0) || any(pixel >= mapSize)) return 1;
    float2 texelUv = (float2(pixel) + 0.5) * ShadowParameters.y;
    // The signed geometric-plane correction is local to this bilinear tap.
    // Extrapolating it across the world filter radius exposes triangle edges.
    float correction = clamp(dot(texelUv - tapUv, depthGradient) - wideAllowance,
        -ShadowFilterParameters.y, ShadowFilterParameters.y);
    float comparisonDepth = receiverDepth - ShadowParameters.z + correction;
    return step(comparisonDepth, KeyShadowTexture.Load(int3(pixel, 0)));
}

float FilteredShadowTap(float2 sampleUv, float receiverDepth,
    float2 depthGradient, float wideAllowance)
{
    float2 texelPosition = sampleUv / ShadowParameters.y - 0.5;
    int2 pixel = int2(floor(texelPosition));
    float2 blend = frac(texelPosition);
    // Interpolate comparison results, never depth values. Correct each of the
    // four receiver depths individually, including its subtexel displacement.
    float topLeft = ShadowTexelVisibility(pixel, sampleUv, receiverDepth, depthGradient, wideAllowance);
    float topRight = ShadowTexelVisibility(pixel + int2(1, 0), sampleUv, receiverDepth, depthGradient, wideAllowance);
    float bottomLeft = ShadowTexelVisibility(pixel + int2(0, 1), sampleUv, receiverDepth, depthGradient, wideAllowance);
    float bottomRight = ShadowTexelVisibility(pixel + int2(1, 1), sampleUv, receiverDepth, depthGradient, wideAllowance);
    return lerp(lerp(topLeft, topRight, blend.x), lerp(bottomLeft, bottomRight, blend.x), blend.y);
}

float KeyShadowVisibility(float3 worldPosition, float3 geometricNormal)
{
    if (ShadowParameters.x < 0.5) return 1;
    float facing = dot(geometricNormal, normalize(KeyLightDirection.xyz));
    // Always offset outwards along the smooth surface normal. Reversing this
    // direction at N.L=0 makes the lookup jump across the shadow map.
    float3 offset = geometricNormal
        * ShadowParameters.w * (1 - saturate(abs(facing)));
    float4 projected = mul(float4(worldPosition + offset, 1), LightViewProjection);
    float3 lightPosition = projected.xyz / projected.w;
    float2 uv = lightPosition.xy * float2(0.5, -0.5) + 0.5;
    // Use the actual triangle plane only within each bilinear texel footprint.
    // The lookup origin stays smoothly biased; no flat triangle normal steers it.
    float4 surfaceProjected = mul(float4(worldPosition, 1), LightViewProjection);
    float3 surfacePosition = surfaceProjected.xyz / surfaceProjected.w;
    surfacePosition.xy *= float2(0.5, -0.5);
    float3 dx = ddx(surfacePosition);
    float3 dy = ddy(surfacePosition);
    float determinant = dx.x * dy.y - dx.y * dy.x;
    float2 depthGradient = 0;
    if (abs(determinant) > 1e-12)
        depthGradient = float2(dy.y * dx.z - dx.y * dy.z,
                               dx.x * dy.z - dy.x * dx.z) / determinant;
    // For the wider taps, use a one-sided slope allowance from the interpolated
    // smooth normal. It neither fits a triangle plane across other triangles
    // nor increases the comparison depth on one side of the receiver.
    // Orthographic VP columns are orthogonal; dividing by squared column
    // length applies the inverse-transpose needed for a projected plane normal.
    float3 columnX = float3(LightViewProjection[0][0], LightViewProjection[1][0], LightViewProjection[2][0]);
    float3 columnY = float3(LightViewProjection[0][1], LightViewProjection[1][1], LightViewProjection[2][1]);
    float3 columnZ = float3(LightViewProjection[0][2], LightViewProjection[1][2], LightViewProjection[2][2]);
    float3 planeNormal = float3(
        dot(geometricNormal, columnX) / dot(columnX, columnX),
        dot(geometricNormal, columnY) / dot(columnY, columnY),
        dot(geometricNormal, columnZ) / dot(columnZ, columnZ));
    float2 smoothDepthSlope = 2 * abs(planeNormal.xy) / max(abs(planeNormal.z), 1e-8);
    if (any(uv < 0) || any(uv > 1) || lightPosition.z < 0 || lightPosition.z > 1)
        return 1;
    float visibility = 0;
    [unroll]
    for (int y = -1; y <= 1; ++y)
    {
        [unroll]
        for (int x = -1; x <= 1; ++x)
        {
            float2 tapOffset = float2(x, y) * ShadowFilterParameters.x;
            float wideAllowance = min(dot(abs(tapOffset), smoothDepthSlope), ShadowFilterParameters.y);
            // Fixed separable tent weights [1,2,1] in each dimension, sum 16.
            float weight = (x == 0 ? 2 : 1) * (y == 0 ? 2 : 1);
            visibility += weight * FilteredShadowTap(uv + tapOffset, lightPosition.z, depthGradient, wideAllowance);
        }
    }
    return visibility / 16;
}

cbuffer PostProcessConstants : register(b4)
{
    row_major float4x4 InverseProjection;
    float4 PixelSizeAndSamples;
    float4 DepthParameters;
    float4 BloomParameters;
    float4 DisplayParameters;
    float4 DisplayBackground;
    float4 BloomTint;
    // Normalized UV direction for the separable bloom blur.
    float4 BloomPassParameters;
    // Independent world-space AO radii and strengths, followed by blur controls.
    float4 AoRadiusParameters;
    float4 AoFilterParameters;
    float4 AoParameters;
};

Texture2D SceneColorTexture : register(t10);
Texture2DMS<float> SceneDepthMsaaTexture : register(t11);
Texture2D SceneDepthSingleTexture : register(t12);
Texture2DMS<float4> SceneNormalMsaaTexture : register(t13);
Texture2D SceneNormalSingleTexture : register(t14);
Texture2D SceneAmbientDiffuseTexture : register(t18);
Texture2D PostBloomTexture : register(t19);
Texture2D GradingLutTexture : register(t20);
Texture2D<float4> AoSurfaceTexture : register(t21);
Texture2D<float2> AoVisibilityTexture : register(t22);
Texture2DMS<float4> OpaquePlaneMsaaTexture : register(t23);
Texture2D<float4> OpaquePlaneSingleTexture : register(t24);
Texture2D<float4> AoReceiverPlaneTexture : register(t25);
Texture2DMS<float4> GameNormalMsaaTexture : register(t26);
Texture2D<float4> GameNormalSingleTexture : register(t27);
SamplerState PostSampler : register(s1);

cbuffer SkinningConstants : register(b2)
{
    row_major float4x4 BoneMatrices[128];
};

cbuffer MeshConstants : register(b3)
{
    float4 SkinningParameters;
};

struct VertexInput
{
    float3 Position : POSITION;
    float3 Normal : NORMAL;
    uint4 BoneIndices : BLENDINDICES0;
    float4 BoneWeights : BLENDWEIGHT0;
};

struct VertexOutput
{
    float4 Position : SV_POSITION;
    float3 WorldPosition : TEXCOORD0;
    float3 Normal : TEXCOORD1;
};

VertexOutput VSViewport(VertexInput input)
{
    VertexOutput output;
    float4 localPosition = float4(input.Position, 1);
    float3 localNormal = input.Normal;
    if (SkinningParameters.x > 0.5)
    {
        float4 skinnedPosition = 0;
        float3 skinnedNormal = 0;
        float totalWeight = 0;
        float4 effectiveWeights = input.BoneWeights;
        if (dot(effectiveWeights, float4(1, 1, 1, 1)) <= 0.000001)
        {
            effectiveWeights.x = 1;
        }
        [unroll]
        for (int influence = 0; influence < 4; ++influence)
        {
            float weight = effectiveWeights[influence];
            if (weight > 0)
            {
                uint boneIndex = input.BoneIndices[influence];
                skinnedPosition += mul(localPosition, BoneMatrices[boneIndex]) * weight;
                skinnedNormal += mul(float4(localNormal, 0), BoneMatrices[boneIndex]).xyz * weight;
                totalWeight += weight;
            }
        }
        if (totalWeight > 0.000001)
        {
            localPosition = skinnedPosition / totalWeight;
            localNormal = normalize(skinnedNormal / totalWeight);
        }
    }
    output.Position = mul(localPosition, WorldViewProjection);
    output.WorldPosition = localPosition.xyz;
    output.Normal = normalize(localNormal);
    return output;
}

// Neutral geometry and material-family diagnostics are viewport displays, not material approximations.
float4 PSViewport(VertexOutput input, out float4 aoNormalTarget : SV_TARGET1,
    out float4 ambientDiffuseTarget : SV_TARGET2, out float4 receiverPlaneTarget : SV_TARGET3) : SV_TARGET0
{
    float3 normal = normalize(input.Normal);
    float3 plane = cross(ddx(input.WorldPosition), ddy(input.WorldPosition));
    plane = dot(plane, plane) > 1e-12 ? normalize(plane) : normal;
    if (dot(plane, CameraPosition.xyz - input.WorldPosition) < 0) plane = -plane;
    receiverPlaneTarget = float4(normalize(mul(float4(plane, 0), View).xyz) * 0.5 + 0.5, 1);
    aoNormalTarget = float4(normalize(mul(float4(normal, 0), View).xyz) * 0.5 + 0.5, 1);
    ambientDiffuseTarget = float4(ViewportColor.rgb * 0.35, 1);
    float light = 0.35 + 0.65 * saturate(dot(normal, normalize(KeyLightDirection.xyz)));
    return float4(ViewportColor.rgb * lerp(light, 1, ViewportColor.a), 1);
}

struct PostVertexOutput
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
};

PostVertexOutput VSPostProcess(uint vertexId : SV_VertexID)
{
    PostVertexOutput output;
    float2 uv = float2((vertexId << 1) & 2, vertexId & 2);
    output.TexCoord = uv;
    output.Position = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return output;
}

int2 PostDimensions()
{
    return int2(round(1.0 / PixelSizeAndSamples.xy));
}

bool IsPostPixelValid(int2 pixel)
{
    int2 dimensions = PostDimensions();
    return all(pixel >= 0) && all(pixel < dimensions);
}

float3 ReconstructViewPosition(int2 pixel, float depth)
{
    float2 uv = (float2(pixel) + 0.5) * PixelSizeAndSamples.xy;
    float4 clip = float4(uv.x * 2 - 1, 1 - uv.y * 2, depth, 1);
    float4 view = mul(clip, InverseProjection);
    return view.xyz / max(abs(view.w), 0.000001);
}

float3 DecodeAoNormal(float3 encodedNormal)
{
    return normalize(encodedNormal * 2 - 1);
}

float LoadOpaqueDepth(int2 pixel)
{
    if (!IsPostPixelValid(pixel)) return 1;
    if (PixelSizeAndSamples.z <= 1) return SceneDepthSingleTexture.Load(int3(pixel, 0));
    float nearest = 1;
    [unroll]
    for (int sampleIndex = 0; sampleIndex < 4; ++sampleIndex)
        if (sampleIndex < (int)PixelSizeAndSamples.z)
            nearest = min(nearest, SceneDepthMsaaTexture.Load(pixel, sampleIndex));
    return nearest;
}

float3 DepthSurfaceNormal(int2 pixel, float depth)
{
    // Choose the closer depth neighbour on each axis so silhouette edges
    // and nearby overlapping cards do not dominate the receiver normal.
    int2 xStep = int2(1, 0), yStep = int2(0, 1);
    float left = LoadOpaqueDepth(pixel - xStep), right = LoadOpaqueDepth(pixel + xStep);
    float up = LoadOpaqueDepth(pixel - yStep), down = LoadOpaqueDepth(pixel + yStep);
    float3 center = ReconstructViewPosition(pixel, depth);
    float3 dx = abs(left - depth) < abs(right - depth)
        ? center - ReconstructViewPosition(pixel - xStep, left)
        : ReconstructViewPosition(pixel + xStep, right) - center;
    float3 dy = abs(up - depth) < abs(down - depth)
        ? center - ReconstructViewPosition(pixel - yStep, up)
        : ReconstructViewPosition(pixel + yStep, down) - center;
    float3 normal = cross(dy, dx);
    return dot(normal, normal) > 1e-20 ? normalize(normal) : float3(0, 0, 1);
}

float3 GameNormalToView(float3 encoded)
{
    // Game world axes map to (Y, Z, X) in the viewport.
    return normalize(mul(float4(encoded.yzx * 2 - 1, 0), View).xyz);
}

uint MatchOpaqueSamples(float4 position)
{
    int2 pixel = int2(position.xy);
    // Match the depth written by the cooked base pass, including its alpha
    // cutouts. Match each MSAA sample using the viewport raster depth plane.
    // The cooked and viewport transforms round differently, especially in
    // close oblique views. 64 ULPs forgive that difference without accepting
    // receivers substantially in front of or behind the visible surface.
    float2 depthSlope = float2(ddx_fine(position.z), ddy_fine(position.z));
    uint receiverCoverage = 0;
    uint samples = (uint)PixelSizeAndSamples.z;
    [unroll]
    for (uint index = 0; index < 4; ++index)
    {
        if (index < samples)
        {
            float depth = samples > 1 ? SceneDepthMsaaTexture.Load(pixel, index) : SceneDepthSingleTexture.Load(int3(pixel, 0));
            float2 offset = samples > 1 ? SceneDepthMsaaTexture.GetSamplePosition(index) : 0;
            float receiverDepth = saturate(position.z + dot(depthSlope, offset));
            if (depth < 1 && abs(asint(depth) - asint(receiverDepth)) <= 64)
                receiverCoverage |= 1u << index;
        }
    }
    return receiverCoverage;
}

float4 PSKeyAttenuation(VertexOutput input, bool isFrontFace : SV_IsFrontFace, out uint receiverCoverage : SV_Coverage) : SV_TARGET
{
    float3 smoothNormal = normalize(input.Normal) * (isFrontFace ? 1 : -1);
    float visibility = KeyShadowVisibility(input.WorldPosition, smoothNormal);
    receiverCoverage = MatchOpaqueSamples(input.Position);
    return visibility.xxxx;
}

float4 PSAoMeshNormal(VertexOutput input, bool isFrontFace : SV_IsFrontFace, out uint receiverCoverage : SV_Coverage) : SV_TARGET
{
    receiverCoverage = MatchOpaqueSamples(input.Position);
    float3 worldNormal = normalize(input.Normal) * (isFrontFace ? 1 : -1);
    // Store game axes so the AO resolve can read either cooked or mesh normals.
    return float4(worldNormal.zxy * 0.5 + 0.5, 1);
}

float4 LoadAoSurface(int2 pixel)
{
    return AoSurfaceTexture.Load(int3(pixel, 0));
}

float2 LoadAoVisibility(int2 pixel)
{
    return AoVisibilityTexture.Load(int3(pixel, 0));
}

float4 PSAoSurfaceMsaa(PostVertexOutput input, out float4 receiverPlane : SV_TARGET1) : SV_TARGET0
{
    int2 pixel = int2(input.Position.xy);
    float nearestDepth = 1;
    float3 nearestNormal = float3(0, 0, 1);
    bool hasViewportSurface = false;
    receiverPlane = float4(0.5, 0.5, 1, 0);
    [unroll]
    for (int sampleIndex = 0; sampleIndex < 4; ++sampleIndex)
    {
        if (sampleIndex < (int)PixelSizeAndSamples.z)
        {
            float depth = SceneDepthMsaaTexture.Load(pixel, sampleIndex);
            if (depth < nearestDepth)
            {
                nearestDepth = depth;
                nearestNormal = DecodeAoNormal(
                    SceneNormalMsaaTexture.Load(pixel, sampleIndex).rgb);
                receiverPlane = OpaquePlaneMsaaTexture.Load(pixel, sampleIndex);
                hasViewportSurface = receiverPlane.a > 0.5;
                receiverPlane.a = sampleIndex;
            }
        }
    }
    if (DepthParameters.z > 0.5 && nearestDepth < 0.99999 && !hasViewportSurface)
    {
        nearestNormal = DepthSurfaceNormal(pixel, nearestDepth);
        receiverPlane.rgb = nearestNormal * 0.5 + 0.5;
        float4 gameNormal = GameNormalMsaaTexture.Load(pixel, (int)receiverPlane.a);
        if (gameNormal.a > 0.5) nearestNormal = GameNormalToView(gameNormal.rgb);
    }
    return float4(nearestNormal * 0.5 + 0.5, nearestDepth);
}

float4 PSAoSurfaceSingle(PostVertexOutput input, out float4 receiverPlane : SV_TARGET1) : SV_TARGET0
{
    int2 pixel = int2(input.Position.xy);
    float depth = SceneDepthSingleTexture.Load(int3(pixel, 0)).r;
    receiverPlane = OpaquePlaneSingleTexture.Load(int3(pixel, 0));
    bool hasViewportSurface = receiverPlane.a > 0.5;
    receiverPlane.a = 0;
    float3 normal = depth < 0.99999
        ? DecodeAoNormal(SceneNormalSingleTexture.Load(int3(pixel, 0)).rgb)
        : float3(0, 0, 1);
    if (DepthParameters.z > 0.5 && depth < 0.99999 && !hasViewportSurface)
    {
        normal = DepthSurfaceNormal(pixel, depth);
        receiverPlane.rgb = normal * 0.5 + 0.5;
        float4 gameNormal = GameNormalSingleTexture.Load(int3(pixel, 0));
        if (gameNormal.a > 0.5) normal = GameNormalToView(gameNormal.rgb);
    }
    return float4(normal * 0.5 + 0.5, depth);
}

// Tangent-horizon accumulation follows the shipped LE HBAO.usf compute path.
// MFE keeps a full-resolution pixel pass and uses precise rsqrt rather than
// deinterleaving or the native approximate reciprocal-square-root instruction.
// NVIDIA's HBAO source notice is retained below for this adaptation.
/*
Copyright (c) 2014-2015, NVIDIA. All rights reserved.
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:
 * Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.
 * Neither the name of its contributors may be used to endorse or promote
   products derived from this software without specific prior written permission.
THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS ``AS IS'' AND ANY EXPRESS
OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES
OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED.
IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/
float2 AoDirection(int index, float phase)
{
    float angle = phase + (6.28318530718 * index / 4.0);
    return float2(cos(angle), sin(angle));
}

float AoTangentElevation(float3 position, float3 normal, float3 screenDirection)
{
    // Intersect the actual normal plane with the perspective screen slice.
    // Unlike the native XY-only approximation, this uses all three normal
    // components. Cross products avoid division by grazing normal Z.
    float facing = dot(normal, position);
    float3 tangent = position * dot(normal, screenDirection) - screenDirection * facing;
    if (facing > 0) tangent = -tangent;
    return tangent.z * rsqrt(max(dot(tangent, tangent), 1e-12));
}

float2 AoSampleOffset(int2 pixel)
{
    // A selected MSAA depth belongs to its subpixel position, not the centre.
    // The preparation pass retains its index alongside the receiver plane.
    return PixelSizeAndSamples.z > 1
        ? SceneDepthMsaaTexture.GetSamplePosition((int)AoReceiverPlaneTexture.Load(int3(pixel, 0)).a)
        : float2(0, 0);
}

float3 ReconstructAoPosition(int2 pixel, float depth, out float3 uncertainty)
{
    float2 uv = (float2(pixel) + 0.5 + AoSampleOffset(pixel)) * PixelSizeAndSamples.xy;
    float4 clip = float4(uv.x * 2 - 1, 1 - uv.y * 2, depth, 1);
    float4 view = mul(clip, InverseProjection);
    float invW = 1 / max(abs(view.w), 1e-6);
    float3 position = view.xyz * invW;
    // Propagate one D32 float depth increment through the inverse projection.
    // This keeps self-plane rejection tied to input precision and camera depth,
    // rather than a broad world-space distance that erases genuine contacts.
    float depthIncrement = asfloat(asuint(depth) + 1) - depth;
    float3 derivative = (InverseProjection[2].xyz - position * InverseProjection[2][3]) * invW;
    uncertainty = abs(derivative * depthIncrement) + abs(position) * 1e-6;
    return position;
}

float AoRadiusVisibility(int2 pixel, float3 centerPosition, float3 centerNormal, float3 receiverPlane,
    float3 centerUncertainty, float radius, float strength)
{
    if (radius <= 0 || strength <= 0) return 1;

    // Perspective projection maps a view-space radius to a pixel radius. The
    // inverse-projection diagonal is reciprocal focal length for this camera.
    float focalX = 1 / max(abs(InverseProjection[0][0]), 1e-6);
    float focalY = 1 / max(abs(InverseProjection[1][1]), 1e-6);
    float2 radiusPixels = radius * float2(focalX, focalY)
        / max(abs(centerPosition.z), 1e-4) / PixelSizeAndSamples.xy * 0.5;

    // Fixed rotation and bounded radial jitter avoid temporal instability.
    // One snapped step per ray keeps its tangent and all sample directions
    // consistent, rather than rounding each radius to a different direction.
    int2 tile = pixel & 3;
    int tileIndex = (tile.x * 5 + tile.y * 3) & 15;
    float phase = tileIndex * (1.57079632679 / 16.0);
    float stepFraction = (0.8 + 0.4 * (((tileIndex * 7) & 15) / 16.0)) / 5.0;
    float radiusSquared = radius * radius;
    float occlusion = 0;
    [unroll]
    for (int directionIndex = 0; directionIndex < 4; ++directionIndex)
    {
        float2 direction = AoDirection(directionIndex, phase);
        int2 sampleStep = (int2)round(direction * radiusPixels * stepFraction);
        if (all(sampleStep == 0)) continue;
        float3 screenDirection = float3(
            2 * sampleStep.x * PixelSizeAndSamples.x / focalX,
            -2 * sampleStep.y * PixelSizeAndSamples.y / focalY, 0);
        // Only the smooth material normal defines the horizon. Putting the flat
        // receiver plane here would change every ray at each triangle edge.
        float horizon = AoTangentElevation(centerPosition, centerNormal, screenDirection);
        [unroll]
        for (int stepIndex = 0; stepIndex < 4; ++stepIndex)
        {
            int2 samplePixel = pixel + sampleStep * (stepIndex + 1);
            if (!IsPostPixelValid(samplePixel)) continue;

            float4 sampleSurface = LoadAoSurface(samplePixel);
            if (sampleSurface.a >= 0.99999) continue;
            float3 sampleUncertainty;
            float3 samplePosition = ReconstructAoPosition(samplePixel, sampleSurface.a, sampleUncertainty);
            float3 offset = samplePosition - centerPosition;
            float distanceSquared = dot(offset, offset);
            if (distanceSquared <= 1e-8 || distanceSquared >= radiusSquared) continue;

            // In RH view space, positive delta Z points toward the camera.
            float elevation = offset.z * rsqrt(distanceSquared);
            float horizonIncrease = saturate(elevation - horizon - DepthParameters.y);
            // Reject samples on this triangle's plane without making that plane
            // a shading baseline. RGBA16F normal quantization also contributes a
            // bounded angular error; the narrow ramp avoids a hard cutoff.
            float planeError = dot(abs(receiverPlane), centerUncertainty + sampleUncertainty)
                + 0.0025 * sqrt(distanceSquared);
            float planeSeparation = abs(dot(receiverPlane, offset));
            float sampleWeight = smoothstep(planeError, 2 * planeError, planeSeparation);
            horizonIncrease *= sampleWeight;
            horizon += horizonIncrease;
            float radialFalloff = saturate(1 - distanceSquared / radiusSquared);
            occlusion += horizonIncrease * radialFalloff;
        }
    }
    float multiplier = strength / max(1 - DepthParameters.y, 0.1);
    return saturate(1 - 2 * occlusion * multiplier / 16.0);
}

float2 PSAmbientOcclusion(PostVertexOutput input) : SV_TARGET
{
    int2 pixel = int2(input.Position.xy);
    float4 centerSurface = LoadAoSurface(pixel);
    if (centerSurface.a >= 0.99999)
        return float2(1, 1);

    float3 centerUncertainty;
    float3 centerPosition = ReconstructAoPosition(pixel, centerSurface.a, centerUncertainty);
    float3 centerNormal = DecodeAoNormal(centerSurface.rgb);
    float3 receiverPlane = DecodeAoNormal(AoReceiverPlaneTexture.Load(int3(pixel, 0)).rgb);
    return float2(
        AoRadiusVisibility(pixel, centerPosition, centerNormal, receiverPlane,
            centerUncertainty, AoRadiusParameters.x, AoRadiusParameters.z),
        AoRadiusVisibility(pixel, centerPosition, centerNormal, receiverPlane,
            centerUncertainty, AoRadiusParameters.y, AoRadiusParameters.w));
}

float2 PSAoBlur(PostVertexOutput input) : SV_TARGET
{
    int2 pixel = int2(input.Position.xy);
    float4 centerSurface = LoadAoSurface(pixel);
    float2 centerVisibility = LoadAoVisibility(pixel);
    if (centerSurface.a >= 0.99999) return float2(1, 1);

    float3 centerPosition = ReconstructViewPosition(pixel, centerSurface.a);
    float sigma = max(AoFilterParameters.z, 1e-5);
    float2 result = 0;
    float totalWeight = 0;
    [unroll]
    for (int tapIndex = -2; tapIndex <= 2; ++tapIndex)
    {
        int2 tapPixel = pixel + (int2)round(AoFilterParameters.xy * tapIndex);
        if (!IsPostPixelValid(tapPixel)) continue;
        float4 tapSurface = LoadAoSurface(tapPixel);
        if (tapSurface.a >= 0.99999) continue;

        float3 tapPosition = ReconstructViewPosition(tapPixel, tapSurface.a);
        // Native HBAO blur uses view-depth separation. Reusing shading tangent
        // planes here would reintroduce the normal/triangle mismatch in filtering.
        float depthDistance = tapPosition.z - centerPosition.z;
        float depthWeight = exp(-0.5 * (depthDistance / sigma) * (depthDistance / sigma));
        float spatialWeight = tapIndex == 0 ? 6 : (abs(tapIndex) == 1 ? 4 : 1);
        float weight = spatialWeight * depthWeight;
        // Accumulate differences so a constant visibility field stays exact,
        // including fully unoccluded input at zero strength.
        result += (LoadAoVisibility(tapPixel) - centerVisibility) * weight;
        totalWeight += weight;
    }
    return totalWeight > 1e-6 ? saturate(centerVisibility + result / totalWeight) : centerVisibility;
}

float4 PSApplyAmbientOcclusion(PostVertexOutput input) : SV_TARGET
{
    float4 scene = SceneColorTexture.SampleLevel(PostSampler, input.TexCoord, 0);
    float4 ambient = SceneAmbientDiffuseTexture.SampleLevel(PostSampler, input.TexCoord, 0);
    float2 visibility = AoVisibilityTexture.Load(int3(int2(input.Position.xy), 0));
    float ao = pow(saturate(visibility.x * visibility.y), AoParameters.x);
    return float4(scene.rgb - ambient.rgb + ambient.rgb * ao, scene.a);
}

bool IsDisplayBackground(float2 uv, float3 color)
{
    // Ambient alpha also tracks surface coverage, including materials whose
    // diffuse ambient is zero. Additive emission leaves alpha unchanged, so
    // require the clear colour as well before treating a pixel as background.
    return SceneAmbientDiffuseTexture.SampleLevel(PostSampler, uv, 0).a <= 0.000001
        && all(abs(color - DisplayBackground.rgb) < 0.000001);
}

float4 PSBloomExtract(PostVertexOutput input) : SV_TARGET
{
    float3 bloom = 0;
    // Extract before downsampling so small HDR highlights are not lost below
    // threshold. Four by four samples cover each quarter-resolution pixel.
    [unroll]
    for (int y = 0; y < 4; ++y)
    {
        [unroll]
        for (int x = 0; x < 4; ++x)
        {
            float2 uv = input.TexCoord + (float2(x, y) - 1.5) * PixelSizeAndSamples.xy;
            float3 scene = SceneColorTexture.SampleLevel(PostSampler, uv, 0).rgb;
            if (!IsDisplayBackground(uv, scene))
            {
                float peak = max(scene.r, max(scene.g, scene.b));
                // Recovered UE3 gather rule: maximum channel, threshold,
                // fixed ramp of two. No per-channel colour subtraction.
                float amount = saturate((peak - BloomParameters.x) * 0.5);
                bloom += max(scene, 0) * amount;
            }
        }
    }
    return float4(bloom * (DisplayParameters.x / 16.0), 1);
}

float4 PSBloomBlur(PostVertexOutput input) : SV_TARGET
{
    float2 texel = BloomPassParameters.xy;
    float sigma = max(BloomPassParameters.z, 0.5);
    int support = (int)ceil(3 * sigma);
    // Visit every texel in the Gaussian support. Spreading a fixed sparse
    // kernel apart instead creates separate copies of small bright sources.
    // Adjacent weights share one bilinear fetch; their weighted position
    // reconstructs both texels without leaving gaps as the radius increases.
    float ratio = exp(-0.5 / (sigma * sigma));
    float ratioStep = ratio * ratio;
    float weight = 1;
    float totalWeight = 1;
    float3 bloom = PostBloomTexture.SampleLevel(PostSampler, input.TexCoord, 0).rgb;
    [loop]
    for (int distance = 1; distance <= support; distance += 2)
    {
        // Incremental Gaussian coefficients avoid exponentials in the loop.
        weight *= ratio;
        ratio *= ratioStep;
        float firstWeight = weight;
        weight *= ratio;
        ratio *= ratioStep;
        float secondWeight = distance < support ? weight : 0;
        float pairWeight = firstWeight + secondWeight;
        float2 offset = texel * (distance + secondWeight / pairWeight);
        bloom += PostBloomTexture.SampleLevel(PostSampler, input.TexCoord + offset, 0).rgb * pairWeight;
        bloom += PostBloomTexture.SampleLevel(PostSampler, input.TexCoord - offset, 0).rgb * pairWeight;
        totalWeight += 2 * pairWeight;
    }
    return float4(bloom / totalWeight, 1);
}

float3 LookupPreviewGrade(float3 color)
{
    color = saturate(color);
    float blue = color.b * 15;
    float slice = floor(blue);
    float2 uv = float2((slice * 16 + color.r * 15 + 0.5) / 256,
                      (color.g * 15 + 0.5) / 16);
    // Clamp the upper slice explicitly at white; never bleed into another tile.
    float2 upperUv = uv + float2(min(slice + 1, 15) - slice, 0) / 16;
    return lerp(GradingLutTexture.SampleLevel(PostSampler, uv, 0).rgb,
                GradingLutTexture.SampleLevel(PostSampler, upperUv, 0).rgb, frac(blue));
}

float3 PreviewFilmicResponse(float3 color)
{
    // Analytic fallback shipped in BioWare's SFX shader. The captured runtime
    // LUT differs; this is a documented preview approximation, not a LUT copy.
    float3 x = max(color - 0.004, 0);
    float3 f = (x * (6.2 * x + 0.5)) / (x * (6.2 * x + 1.7) + 0.06);
    return f * f;
}

float3 EncodeDisplaySrgb(float3 linearColor);
float3 MapDisplayHighlights(float3 color);

float3 ComposeGamePresentation(float3 scene, float3 bloom)
{
    float3 exposedScene = max(scene, 0) * DisplayParameters.x;
    float3 color = exposedScene;
    // Shared LE2-style presentation, independent of the loaded source game.
    color = 1 - exp2(-1.7 * color);
    float luminance = dot(color, float3(0.299, 0.587, 0.114));
    float receiver = saturate(BloomParameters.z * exp2(-3 * luminance));
    float3 bloomContribution = bloom * BloomParameters.y * BloomTint.rgb * receiver;
    color += bloomContribution;
    color = PreviewFilmicResponse(color);
    // Anchor the shared response to Neutral before applying the environment grade.
    // Convert the neutral reference to this route's pre-power grading domain:
    // the final 1/2.2 power cancels this 2.2 power at zero curve strength. This
    // is a domain conversion, not a second display gamma on the final output.
    float3 referenceDisplay = EncodeDisplaySrgb(MapDisplayHighlights(exposedScene + bloomContribution));
    float3 referenceGradeDomain = pow(saturate(referenceDisplay), 2.2);
    color = lerp(referenceGradeDomain, color, DisplayParameters.w);
    color = LookupPreviewGrade(color);
    // This path follows the native post-grade power transfer. WPF receives the
    // encoded bytes directly: do not apply EncodeDisplaySrgb after this power.
    return pow(saturate(color), 1.0 / 2.2);
}

float3 EncodeDisplaySrgb(float3 linearColor)
{
    linearColor = max(linearColor, 0);
    float3 low = linearColor * 12.92;
    float3 high = 1.055 * pow(linearColor, 1.0 / 2.4) - 0.055;
    return float3(
        linearColor.r <= 0.0031308 ? low.r : high.r,
        linearColor.g <= 0.0031308 ? low.g : high.g,
        linearColor.b <= 0.0031308 ? low.b : high.b);
}

float3 MapDisplayHighlights(float3 color)
{
    // Provisional neutral display shoulder: retain dark/midtone linear values,
    // smoothly roll highlights into display range. This is a preview transform,
    // not a recovered BioWare grading curve; preset calibration comes later.
    float3 highlight = 0.8 + 0.2 * (1 - exp(-max(color - 0.8, 0) / 0.2));
    return float3(color.r <= 0.8 ? color.r : highlight.r,
        color.g <= 0.8 ? color.g : highlight.g,
        color.b <= 0.8 ? color.b : highlight.b);
}

float4 PSPostProcess(PostVertexOutput input) : SV_TARGET
{
    float4 scene = SceneColorTexture.SampleLevel(PostSampler, input.TexCoord, 0);
    float3 color = scene.rgb;
    if (DisplayParameters.y > 0.5)
    {
        bool background = IsDisplayBackground(input.TexCoord, scene.rgb);
        float3 bloom = PostBloomTexture.SampleLevel(PostSampler, input.TexCoord, 0).rgb;
        if (!background)
            return float4(saturate(ComposeGamePresentation(color, bloom)), scene.a);
        // Grade/tone mapping must not recolour the selected backdrop. Bloom
        // can still spread across silhouettes in linear display space.
        color = scene.rgb + bloom * BloomParameters.y * BloomTint.rgb;
        return float4(saturate(EncodeDisplaySrgb(color)), scene.a);
    }
    // B8G8R8A8_UNorm and WPF Bgra32 consume encoded bytes without another
    // sRGB conversion. This is the sole display encoding in the pipeline.
    return float4(saturate(EncodeDisplaySrgb(color)), scene.a);
}
