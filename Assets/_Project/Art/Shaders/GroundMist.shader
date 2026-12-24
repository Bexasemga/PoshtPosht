// Утренний туман и пыльный ветер: экранный проход после прозрачных предметов. Луч от камеры до поверхности идёт сквозь низкий слой
// с клубами; каждый шаг освещён солнцем по карте теней — между навесами и деревьями видны косые лучи. Под куполом и в метро воздух чистый.
// _PoshtMist: x — туман 0..1, y — пыль 0..1, z — толщина слоя, м, w — время ветра, м.
Shader "Hidden/Posht/GroundMist"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Blend One SrcAlpha, Zero One
        Pass
        {
            Name "GroundMist"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _PoshtMist, _PoshtMistColor, _PoshtDustColor, _PoshtSunColor, _PoshtSunDir;

            float H(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y);
            }
            float VN3(float3 p)
            {
                float z = floor(p.y), f = p.y - z; f = f * f * (3 - 2 * f);
                return lerp(VN(p.xz + z * 19.19), VN(p.xz + (z + 1) * 19.19), f);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = depth < 1e-6;
            #else
                bool sky = depth > 0.99999;
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
            #endif
                float3 C = _WorldSpaceCameraPos, P = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP), D = P - C;
                float L = length(D); D /= max(L, 1e-3);
                float far = 150;
                L = sky ? far : min(L, far);
                float H0 = _PoshtMist.z;
                if (D.y > 1e-3) L = min(L, max(0, (H0 * 3.2 - C.y) / D.y));              // выше слоя идти незачем
                if (L < 0.5 || C.y < -1.5) return half4(0, 0, 0, 1);

                const int N = 18;
                float j = InterleavedGradientNoise(i.positionCS.xy, 0);
                half mu = saturate(dot(D, normalize(_PoshtSunDir.xyz)));
                half phase = 0.32h + 1.5h * mu * mu * mu * mu + 3.0h * pow(mu, 24);        // против солнца туман светится
                half3 sun = _PoshtSunColor.rgb;
                float3 lightSum = 0; float T = 1, prev = 0;
                [loop] for (int k = 0; k < N; k++)
                {
                    float u = (k + j) / N, t = L * u * (0.35 + 0.65 * u), u1 = (k + 1.0) / N, tn = L * u1 * (0.35 + 0.65 * u1);
                    float ds = tn - prev; prev = tn;
                    float3 p = C + D * t;
                    float open = smoothstep(35.5, 40.0, length(p.xz)) + step(28, p.y);      // под куполом тумана нет
                    float y = max(p.y, 0);
                    float3 q = float3(p.x - _PoshtMist.w * 0.9, p.y * 1.6 - _PoshtMist.w * 0.05, p.z - _PoshtMist.w * 0.43);
                    float n = VN3(q * 0.085) * 0.62 + VN3(q * 0.27 + 9.1) * 0.38;
                    float puff = smoothstep(0.28, 0.78, n);
                    float mist = _PoshtMist.x * exp(-y / H0) * (0.18 + 1.25 * puff) * 0.034;
                    float3 r = float3(q.x * 0.35, q.y, q.z * 0.35);
                    float dust = _PoshtMist.y * exp(-y / (H0 * 1.7)) * (0.25 + 1.3 * smoothstep(0.35, 0.8, VN3(r * 0.3) * 0.6 + n * 0.4)) * 0.026;
                    float dens = (mist + dust) * saturate(open);
                    if (dens < 1e-5) continue;
                    half sh = MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
                    half3 col = lerp(_PoshtMistColor.rgb, _PoshtDustColor.rgb, saturate(dust / (mist + dust + 1e-6)));
                    half3 lit = col * (_PoshtMistColor.a + sun * (phase * 0.42h * sh));
                    float a = 1 - exp(-dens * ds);
                    lightSum += lit * (a * T); T *= 1 - a;
                }
                return half4(lightSum, T);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
