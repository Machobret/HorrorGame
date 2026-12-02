Shader "ExaltFall/Tutorial Camera Mist"
{
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _TutorialFogPlayerCenter;
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 offset = (input.uv - .5) * 2;
                half alpha = 1 - smoothstep(0, 1, dot(offset, offset));
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.world - eye);
                float3 toPlayer = _TutorialFogPlayerCenter.xyz + float3(0, .85, 0) - eye;
                float sightline = length(toPlayer - ray * max(0, dot(toPlayer, ray)));
                return half4(input.color.rgb, input.color.a * alpha * alpha * smoothstep(1.4, 2.4, sightline));
            }
            ENDHLSL
        }
    }
}
