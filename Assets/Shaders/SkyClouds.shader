// Overcast clouds over the camera's background colour. Drawn as a 2x multiply (0.5 changes nothing), so the background
// stays the scene's one sky colour: the lightning glow, the dark voices fog and the void still work through it. The
// pattern fades out as the fog closes in, where no sky can be seen. One texture sample, no light, no depth write.
// Mesh colours (SiteGreyboxBuilder.BuildSky): r = half the brightness at this height, a = how much cloud shows.
Shader "WorkingAtHeight/Sky Clouds"
{
    Properties
    {
        _BaseMap("Clouds (grey, tiles)", 2D) = "gray" {}
        _Contrast("Cloud contrast", Range(0, 0.6)) = 0.2
        _HazeDistance("Distance at which fog hides the sky, metres", Float) = 150
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-400" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor SrcColor, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Contrast;
                float _HazeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half2 shade : TEXCOORD1;   // brightness, cloud contrast
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                // Linear fog: what is left of the view at the haze distance (0.71 in the day's light haze).
                half clear = saturate((_HazeDistance * unity_FogParams.z + unity_FogParams.w) / 0.7);
                output.shade = half2(lerp(1.0, input.color.r * 2.0, clear), _Contrast * input.color.a * clear);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half cloud = sqrt(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).r) * 2.0 - 1.0;
                half value = 0.5 * input.shade.x * (1.0 + input.shade.y * cloud);
                return half4(value, value, value, 1.0);
            }
            ENDHLSL
        }
    }
}
