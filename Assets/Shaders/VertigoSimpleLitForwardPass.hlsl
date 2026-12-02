#ifndef UNIVERSAL_SIMPLE_LIT_PASS_INCLUDED
#define UNIVERSAL_SIMPLE_LIT_PASS_INCLUDED
#include "Vertigo.hlsl"

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

struct Attributes
{
    float4 positionOS    : POSITION;
    float3 normalOS      : NORMAL;
    float4 tangentOS     : TANGENT;
    float2 texcoord      : TEXCOORD0;
    float2 staticLightmapUV    : TEXCOORD1;
    float2 dynamicLightmapUV    : TEXCOORD2;
#ifdef _VERTEX_WIND
    half4 color          : COLOR;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float2 uv                       : TEXCOORD0;

    float3 positionWS                  : TEXCOORD1;    // xyz: posWS

    #ifdef _NORMALMAP
        half4 normalWS                 : TEXCOORD2;    // xyz: normal, w: viewDir.x
        half4 tangentWS                : TEXCOORD3;    // xyz: tangent, w: viewDir.y
        half4 bitangentWS              : TEXCOORD4;    // xyz: bitangent, w: viewDir.z
    #else
        half3  normalWS                : TEXCOORD2;
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        half4 fogFactorAndVertexLight  : TEXCOORD5; // x: fogFactor, yzw: vertex light
    #else
        half  fogFactor                 : TEXCOORD5;
    #endif

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        float4 shadowCoord             : TEXCOORD6;
    #endif

    DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 7);

#ifdef DYNAMICLIGHTMAP_ON
    float2  dynamicLightmapUV : TEXCOORD8; // Dynamic lightmap UVs
#endif

#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD9;
#endif

    float4 positionCS                  : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

void InitializeInputData(Varyings input, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;

    inputData.positionWS = input.positionWS;
#if defined(DEBUG_DISPLAY)
    inputData.positionCS = input.positionCS;
#endif

    #ifdef _NORMALMAP
        half3 viewDirWS = half3(input.normalWS.w, input.tangentWS.w, input.bitangentWS.w);
        inputData.tangentToWorld = half3x3(input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
        inputData.normalWS = TransformTangentToWorld(normalTS, inputData.tangentToWorld);
    #else
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(inputData.positionWS);
        inputData.normalWS = input.normalWS;
    #endif

    inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS);
    viewDirWS = SafeNormalize(viewDirWS);

    inputData.viewDirectionWS = viewDirWS;

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        inputData.shadowCoord = input.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
    #else
        inputData.shadowCoord = float4(0, 0, 0, 0);
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        inputData.fogCoord = InitializeInputDataFog(float4(inputData.positionWS, 1.0), input.fogFactorAndVertexLight.x);
        inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
    #else
        inputData.fogCoord = InitializeInputDataFog(float4(inputData.positionWS, 1.0), input.fogFactor);
        inputData.vertexLighting = half3(0, 0, 0);
    #endif
    // Fog by distance from the eye, per pixel: a sphere around the trainee. URP's own fog uses the view depth per
    // vertex, so the fog edge is a plane that turns with the head and big triangles (the ground, long walls) brighten
    // and darken as a whole: the dark fog (vertigo variant DarkFog) flickered and was not round (user feedback 2026-12-10).
    inputData.fogCoord = ComputeFogFactorZ0ToFar(distance(inputData.positionWS, GetCameraPositionWS()));

    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

    #if defined(DEBUG_DISPLAY)
    #if defined(DYNAMICLIGHTMAP_ON)
    inputData.dynamicLightmapUV = input.dynamicLightmapUV.xy;
    #endif
    #if defined(LIGHTMAP_ON)
    inputData.staticLightmapUV = input.staticLightmapUV;
    #else
    inputData.vertexSH = input.vertexSH;
    #endif
    #if defined(USE_APV_PROBE_OCCLUSION)
    inputData.probeOcclusion = input.probeOcclusion;
    #endif
    #endif
}

void InitializeBakedGIData(Varyings input, inout InputData inputData)
{
#if defined(_SCREEN_SPACE_IRRADIANCE)
    inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, input.positionCS.xy);
#elif defined(DYNAMICLIGHTMAP_ON)
    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.dynamicLightmapUV, input.vertexSH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
#elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    inputData.bakedGI = SAMPLE_GI(input.vertexSH,
        GetAbsolutePositionWS(inputData.positionWS),
        inputData.normalWS,
        inputData.viewDirectionWS,
        input.positionCS.xy,
        input.probeOcclusion,
        inputData.shadowMask);
#else
    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
#endif
}

#if defined(WAH_VEHICLE_REFLECTION)
// Cheap environment reflection for the vehicles only (WorkingAtHeight/Simple Lit Vertigo Vehicle defines
// WAH_VEHICLE_REFLECTION; the plain shader compiles none of this). One small static cubemap captured from the street
// (VehicleReflection.Capture), sampled along the reflected view ray, its mip chosen by smoothness, mixed in with a
// Schlick-style Fresnel. Fragment only: the vertigo stretch in the vertex stage is untouched.
// The texture is a material property (not in UnityPerMaterial), the strengths are constants, so the SRP Batcher
// layout stays that of SimpleLitInput.hlsl.
TEXTURECUBE(_VehicleEnvCube);
SAMPLER(sampler_VehicleEnvCube);

// Reflectance at normal incidence (F0) and its cap at grazing angles. From the plank roofs and bonnets are seen
// near-normal, so F0 carries most of the look; the cap keeps edge-on panels and the insides of wheel arches from
// turning into mirrors (the scene has no reflection occlusion). Glass gets the stronger pair.
#define WAH_VEHICLE_F0_PAINT 0.05
#define WAH_VEHICLE_F0_GLASS 0.10
#define WAH_VEHICLE_GRAZING_PAINT 0.25
#define WAH_VEHICLE_GRAZING_GLASS 0.5

half3 VehicleReflection(half3 color, SurfaceData surfaceData, InputData inputData)
{
    // Smoothness straight from the base-map alpha (surfaceData.alpha is that alpha on opaque materials), not
    // surfaceData.smoothness: the vehicle materials set _SpecularHighlights = 1, which URP's SimpleLit validation reads
    // as "no specular" and so strips _SPECULAR_COLOR and _GLOSSINESS_FROM_BASE_ALPHA, leaving smoothness at 1 everywhere.
    half smoothness = surfaceData.alpha;
    // Base-map alpha is smoothness: tyres 0.2, plastic 0.35, plates 0.4, trim 0.6 get nothing; paint (0.75-0.88),
    // glass, chrome and lamps get the full term. A ramp, not a threshold: ASTC blurs the alpha.
    half shine = saturate((smoothness - 0.6h) * 4.0h);
    // Two texture schemes, told apart by the base map's width (no extra material value: the SRP Batcher layout stays):
    // the v6 palette (64 px, exact cells: paint 0.75-0.82, glass 0.86, no baked AO) and the v7 textures (1024 px: paint
    // 0.85, black paint 0.88, glass 0.92, AO baked into the albedo). Chrome and lamps (0.90-0.95) count as glass in
    // both, which suits them.
    half palette = step(_BaseMap_TexelSize.z, 256.0);
    half glass = lerp(saturate((smoothness - 0.885h) * 40.0h), saturate((smoothness - 0.84h) * 50.0h), palette);
    // v7: the albedo carries the baked ambient occlusion, so dark paint texels are mostly cavities (wheel arches, gaps,
    // the underside), which must not pick up the sky; black v7 paint reflects about half. Glass and the palette
    // (no AO) are exempt.
    half occlusion = lerp(saturate(Luminance(surfaceData.albedo) * 10.0h), 1.0h, max(glass, palette));
    half f0 = lerp(WAH_VEHICLE_F0_PAINT, WAH_VEHICLE_F0_GLASS, glass);
    half grazing = lerp(WAH_VEHICLE_GRAZING_PAINT, WAH_VEHICLE_GRAZING_GLASS, glass);
    half nv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
    half k = (f0 + (grazing - f0) * Pow4(1.0h - nv)) * shine * occlusion;
    half3 r = reflect(-inputData.viewDirectionWS, inputData.normalWS);
    half mip = PerceptualRoughnessToMipmapLevel(1.0h - smoothness);
    half3 env = SAMPLE_TEXTURECUBE_LOD(_VehicleEnvCube, sampler_VehicleEnvCube, r, mip).rgb;
    // Mixed, not added: what the coat reflects it does not pass to the paint underneath (no HDR, so white roofs keep
    // from clipping).
    return lerp(color, env, k);
}
#endif

///////////////////////////////////////////////////////////////////////////////
//                  Vertex and Fragment functions                            //
///////////////////////////////////////////////////////////////////////////////

// Used in Standard (Simple Lighting) shader
Varyings LitPassVertexSimple(Attributes input)
{
    Varyings output = (Varyings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
#ifdef _VERTEX_WIND
    vertexInput.positionWS = WindSway(vertexInput.positionWS, input.color.r);
#endif
    vertexInput.positionWS = VertigoStretch(vertexInput.positionWS);
    vertexInput.positionCS = TransformWorldToHClip(vertexInput.positionWS);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

#if defined(_FOG_FRAGMENT)
        half fogFactor = 0;
#else
        half fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
#endif

    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.positionWS.xyz = vertexInput.positionWS;
    output.positionCS = vertexInput.positionCS;

#ifdef _NORMALMAP
    half3 viewDirWS = GetWorldSpaceViewDir(vertexInput.positionWS);
    output.normalWS = half4(normalInput.normalWS, viewDirWS.x);
    output.tangentWS = half4(normalInput.tangentWS, viewDirWS.y);
    output.bitangentWS = half4(normalInput.bitangentWS, viewDirWS.z);
#else
    output.normalWS = NormalizeNormalPerVertex(normalInput.normalWS);
#endif

    OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
#ifdef DYNAMICLIGHTMAP_ON
    output.dynamicLightmapUV = input.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
#endif
    OUTPUT_SH4(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS), output.vertexSH, output.probeOcclusion);

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        half3 vertexLight = VertexLighting(vertexInput.positionWS, normalInput.normalWS);
        output.fogFactorAndVertexLight = half4(fogFactor, vertexLight);
    #else
        output.fogFactor = fogFactor;
    #endif

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        output.shadowCoord = GetShadowCoord(vertexInput);
    #endif

    return output;
}

// Used for StandardSimpleLighting shader
void LitPassFragmentSimple(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeSimpleLitSurfaceData(input.uv, surfaceData);

#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif

    InitializeBakedGIData(input, inputData);

    half4 color = UniversalFragmentBlinnPhong(inputData, surfaceData);
#if defined(WAH_VEHICLE_REFLECTION)
    // Before the fog, so the dark-fog vertigo variant still swallows the cars.
    color.rgb = VehicleReflection(color.rgb, surfaceData, inputData);
#endif
    color.rgb += surfaceData.albedo * _LightningFlash;
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));

    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
