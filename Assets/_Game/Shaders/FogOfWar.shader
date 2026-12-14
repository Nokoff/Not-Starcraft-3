// Full-screen fog of war: darkens every pixel by the visibility of the ground position under it.
// The fog texture and its mapping are globals set by FogOfWar.cs.
Shader "Hidden/OpenSC3/FogOfWar"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "FogOfWar"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_FogTex);
            SAMPLER(sampler_FogTex);
            float4 _FogParams;      // xy: world min (x, z), zw: 1 / world size
            float4 _FogColor;       // rgb: tint of unexplored ground
            float _FogExploredLight; // brightness of explored but unseen ground

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                #if UNITY_REVERSED_Z
                    float depth = SampleSceneDepth(uv);
                #else
                    float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, SampleSceneDepth(uv));
                #endif
                float3 world = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float2 fogUV = (world.xz - _FogParams.xy) * _FogParams.zw;

                // r: currently visible, g: explored. Outside the map counts as unexplored.
                // A small blur hides the grid's cells.
                float2 t = _FogParams.zw * 1.2;
                half2 fog = SAMPLE_TEXTURE2D(_FogTex, sampler_FogTex, fogUV).rg * 0.36;
                fog += SAMPLE_TEXTURE2D(_FogTex, sampler_FogTex, fogUV + float2(t.x, 0)).rg * 0.16;
                fog += SAMPLE_TEXTURE2D(_FogTex, sampler_FogTex, fogUV - float2(t.x, 0)).rg * 0.16;
                fog += SAMPLE_TEXTURE2D(_FogTex, sampler_FogTex, fogUV + float2(0, t.y)).rg * 0.16;
                fog += SAMPLE_TEXTURE2D(_FogTex, sampler_FogTex, fogUV - float2(0, t.y)).rg * 0.16;
                fog = smoothstep(0.0, 1.0, fog);
                if (any(fogUV < 0) || any(fogUV > 1)) fog = 0;

                half light = lerp(0.0, _FogExploredLight, fog.g);
                light = lerp(light, 1.0, fog.r);
                half3 grey = dot(col.rgb, half3(0.3, 0.59, 0.11));
                half3 dimmed = lerp(grey, col.rgb, 0.45) * light + _FogColor.rgb * (1 - light);
                col.rgb = lerp(dimmed, col.rgb, fog.r);
                return col;
            }
            ENDHLSL
        }
    }
}
