Shader "ExaltFall/Tutorial Ground Envelope"
{
    Properties
    {
        _SurfaceColor ("Surface", Color) = (.23,.24,.23,1)
        _FogColor ("Fog", Color) = (.91,.92,.91,1)
        _Radius ("Visibility radius", Float) = 2.3
        _Falloff ("Edge falloff", Float) = .9
        _GenerateRoad ("Generate road", Float) = 0
        _RoadForward ("Road heading", Vector) = (0,1,0,0)
        _RoadOrigin ("Road origin", Vector) = (0,0,0,0)
        _Asphalt ("Town asphalt", 2D) = "gray" {}
        _PropMap ("Roadside prop texture", 2D) = "white" {}
        _UsePropMap ("Use roadside prop texture", Float) = 0
        _FadePropInFog ("Fade prop into fog", Float) = 0
        _PropFogOpacity ("Whole prop fog opacity", Range(0,1)) = 1
        _RoadOffset ("Road coordinate offset", Vector) = (0,0,0,0)
        _RoadOverlay ("Road overlay", Float) = 0
        _RoadReveal ("Road reveal", Range(0,1)) = 0
        _RoadRevealDirection ("Road reveal direction", Vector) = (0,1,0,0)
        _GroundZWrite ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_GroundZWrite]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _SurfaceColor;
            half4 _FogColor;
            float _Radius;
            float _Falloff;
            float _GenerateRoad;
            float _UsePropMap;
            float _FadePropInFog;
            float _PropFogOpacity;
            float4 _RoadForward;
            float4 _RoadOrigin;
            float4 _RoadOffset;
            float _RoadOverlay;
            float _RoadReveal;
            float4 _RoadRevealDirection;
            CBUFFER_END
            float4 _TutorialFogPlayerCenter;
            float4 _TutorialLampFogCenters[6];
            float _TutorialRoadDashPhase;
            float4 _TutorialRoadTextureForward;
            float4 _TutorialParkedStripe;
            float _TutorialStripeOpacity;
            TEXTURE2D(_Asphalt); SAMPLER(sampler_Asphalt);
            TEXTURE2D(_PropMap); SAMPLER(sampler_PropMap);

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float distanceToPlayer = distance(input.positionWS.xz, _TutorialFogPlayerCenter.xz);
                float clearDistance = max(_Radius * .32, _Radius - _Falloff);
                float fog = smoothstep(clearDistance, _Radius, distanceToPlayer);
                float2 world = input.positionWS.xz;
                float haze = sin(world.x * 1.9 + world.y * 1.15 + _Time.y * .25)
                    * sin(world.y * 2.1 - world.x * .65 - _Time.y * .19);
                half4 surface = _SurfaceColor;
                if (_UsePropMap > .5)
                {
                    surface.rgb *= SAMPLE_TEXTURE2D(_PropMap, sampler_PropMap, input.uv).rgb;
                }
                if (_FadePropInFog > 1.5)
                {
                    float opacity = 1 - smoothstep(max(0, _Radius - _Falloff), _Radius, distanceToPlayer);
                    if (_FadePropInFog > 2.5)
                    {
                        // World-locked coverage gives the solid portions
                        // normal depth testing without per-part alpha sorting.
                        float3 cell = floor(input.positionWS * 40.0);
                        float threshold = frac(dot(cell, float3(.06711056, .75487767, .56984029)));
                        clip(opacity * _PropFogOpacity - max(threshold, .001));
                        return half4(surface.rgb, 1);
                    }
                    return half4(surface.rgb, opacity);
                }
                if (_FadePropInFog > .5)
                    return half4(surface.rgb, _PropFogOpacity);
                if (_GenerateRoad > .5)
                {
                    float2 roadWorld = world + _RoadOffset.xy;
                    float2 forward = _RoadForward.xy;
                    float2 right = float2(forward.y, -forward.x);
                    float2 fromPlayer = _RoadOverlay > .5
                        ? roadWorld - _RoadOrigin.xy
                        : world - _TutorialFogPlayerCenter.xz;
                    float lateral = dot(fromPlayer, right);
                    float across = abs(lateral);
                    float2 textureForward = _TutorialRoadTextureForward.xy;
                    float2 textureRight = float2(textureForward.y, -textureForward.x);
                    // Keep asphalt in world space. Only the painted line is
                    // repositioned when its old section leaves the fog.
                    float textureLateral = dot(roadWorld, right);
                    float along = dot(roadWorld, forward);
                    float2 uv = float2(textureLateral, along) * .5;
                    half3 asphaltSample = SAMPLE_TEXTURE2D(_Asphalt, sampler_Asphalt, uv).rgb;
                    half grain = dot(asphaltSample, half3(.2126, .7152, .0722));
                    // Match the original neutral gray, using the texture only for detail.
                    float wear = sin(along * 1.570796 + textureLateral * 2.4)
                        * cos(along * 4.712389 - textureLateral * 3.1);
                    half asphalt = .275 + (grain - .5) * .18 + wear * .032;
                    float2 stripePosition = fromPlayer;
                    float stripePhase = _TutorialRoadDashPhase + _TutorialRoadTextureForward.z;
                    float stripeEnds = 1;
                    if (_TutorialParkedStripe.w > 0)
                    {
                        stripePosition = roadWorld - _TutorialParkedStripe.xy;
                        stripePhase = _TutorialParkedStripe.z;
                        float extent = _TutorialParkedStripe.w;
                        stripeEnds = 1 - smoothstep(extent * .92, extent, abs(dot(stripePosition, textureForward)));
                    }
                    float stripeDistance = _TutorialParkedStripe.w > 0
                        ? abs(dot(stripePosition, textureRight))
                        : abs(dot(roadWorld, textureRight) - _TutorialRoadTextureForward.w);
                    float edge = max(fwidth(stripeDistance), .015);
                    float stripeAlong = dot(stripePosition, textureForward) + stripePhase;
                    float forwardDistance = dot(world - _TutorialFogPlayerCenter.xz, textureForward);
                    float paint = step(frac(stripeAlong / 5.0), 2.0 / 5.0);
                    if (_TutorialParkedStripe.w <= 0 && _TutorialStripeOpacity < 1)
                    {
                        float firstAhead = smoothstep(.05, .2, forwardDistance) * (1 - smoothstep(2.8, 3.2, forwardDistance));
                        paint *= lerp(firstAhead, 1, _TutorialStripeOpacity);
                    }
                    float center = (1 - smoothstep(.06, .06 + edge, stripeDistance)) * paint * stripeEnds * _TutorialStripeOpacity;
                    surface.rgb = lerp(half3(asphalt, asphalt, asphalt), half3(.86,.73,.4), center * .65);
                    // Stretch the player-centered falloff along the road so
                    // it fades continuously instead of ending at a crosswise cutoff.
                    float shoulderFog = smoothstep(2.2, 3.0, across);
                    if (_RoadOverlay <= .5)
                    {
                        float2 fromFogCenter = world - _TutorialFogPlayerCenter.xz;
                        float roadDistance = length(float2(dot(fromFogCenter, right), dot(fromFogCenter, forward) * .72));
                        fog = smoothstep(clearDistance, _Radius, roadDistance);
                        fog = saturate(fog + haze * .18 * fog * (1 - fog));
                    }
                    fog = max(fog, shoulderFog);
                }
                float lampPool = 0;
                [unroll] for (int i = 0; i < 6; i++)
                    lampPool = max(lampPool, _TutorialLampFogCenters[i].w *
                        (1 - smoothstep(.3, 2.1, distance(world, _TutorialLampFogCenters[i].xz))));
                fog -= fog * (1 - fog) * lampPool * .65;
                half4 result = lerp(surface, _FogColor, fog);
                if (_RoadOverlay > .5)
                {
                    float ahead = dot(world - _TutorialFogPlayerCenter.xz, _RoadRevealDirection.xy);
                    float directional = saturate(ahead / max(_Radius, .01)) - .5;
                    float progress = saturate(_RoadReveal + directional * sin(_RoadReveal * 3.14159) * .6);
                    result.a = (1 - smoothstep(0, 1, progress)) * (1 - fog);
                }
                return result;
            }
            ENDHLSL
        }
    }
}
