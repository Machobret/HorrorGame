Shader "ExaltFall/Tutorial World Fog"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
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
            float _TutorialMistTime;
            float4 _TutorialLampFogCenters[6];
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

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031, .11369));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float height = input.world.y - 2000.0;
                float2 drift = float2(-.33 - height * .08, .12) * _TutorialMistTime;
                float2 p = (input.world.xz + drift) * float2(.31, .53) + height * 7.1;
                float clouds = smoothstep(.37, .74, Noise(p) * .62 + Noise(p * 2.13) * .26 + Noise(p * 4.1) * .12);
                float playerDistance = distance(input.world.xz, _TutorialFogPlayerCenter.xz);
                float edge = smoothstep(1.55, 5.8, playerDistance) * (1 - smoothstep(13, 22, playerDistance));
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.world - eye);
                float3 toPlayer = _TutorialFogPlayerCenter.xyz + float3(0, .85, 0) - eye;
                float sightline = length(toPlayer - ray * max(0, dot(toPlayer, ray)));
                edge *= smoothstep(.85, 3.1, sightline);
                float lampPool = 0;
                [unroll] for (int i = 0; i < 6; i++)
                    lampPool = max(lampPool, _TutorialLampFogCenters[i].w *
                        (1 - smoothstep(.3, 2.1, distance(input.world.xz, _TutorialLampFogCenters[i].xz))));
                return half4(.54, .57, .56, (.07 + clouds * .29) * edge * (1 - lampPool * .38));
            }
            ENDHLSL
        }
    }
}
