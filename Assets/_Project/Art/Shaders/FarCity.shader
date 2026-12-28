// Дальние дома за дорогой: лёгкие коробки с запечёнными фасадами (generate_farcity.py). RGB — фасад, A — где окно.
// UV1 — номер комнаты (стояк, этаж), цвет вершины — оттенок дома и его номер (A). Вечером окна зажигаются в разных комнатах в разный час,
// оттенок лампы у каждой свой — как в Posht/Window, но без комнаты за стеклом. Тени и коллайдеров нет.
Shader "Posht/FarCity"
{
    Properties { [MainTexture] _BaseMap("Фасады", 2D) = "white" {} [MainColor] _BaseColor("Цвет", Color) = (1,1,1,1) _Lit("Доля горящих окон", Range(0,1)) = 0.42 _Glow("Яркость окон", Range(0,4)) = 1.5 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial) float4 _BaseMap_ST; half4 _BaseColor; half _Lit, _Glow; CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PoshtCloudShadow.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float _PoshtNight; float4 _PoshtHorizon, _PoshtZenith;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 cell : TEXCOORD1; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float2 cell : TEXCOORD1; float3 w : TEXCOORD2; half3 n : TEXCOORD3; half4 col : TEXCOORD4; float fog : TEXCOORD5; };
            V vert(A i)
            {
                V o;
                o.w = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv; o.cell = i.cell; o.col = i.col; o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }
            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 N = normalize(i.n);
                float3 view = GetWorldSpaceNormalizeViewDir(i.w);
                Light L = GetMainLight();
                half3 sun = L.color * PoshtCloudShadow(i.w);
                half win = t.a;
                half3 alb = t.rgb * _BaseColor.rgb * lerp(i.col.rgb, 1, win);
                half3 c = alb * (SampleSH(N) + sun * saturate(dot(N, L.direction)));

                // стекло днём: небо у горизонта и солнечный зайчик — у каждого окна свой наклон, вспыхивают не все разом
                float2 id = floor(i.cell); float seed = floor(i.col.a * 255.0 + 0.5);
                float who = H21(id * 3.17 + seed * 5.9), hue = H21(id.yx * 4.3 + seed * 1.7);
                float3 Ng = normalize(N + (float3(who, hue, frac(who * 7.3)) - 0.5) * 0.05);
                float3 R = reflect(-view, Ng);
                half fres = 0.08 + 0.92 * pow(1 - saturate(dot(Ng, view)), 5);
                c += win * (lerp(_PoshtHorizon.rgb, _PoshtZenith.rgb, saturate(R.y)) * fres + sun * pow(saturate(dot(R, L.direction)), 400) * 5) * (1 - _PoshtNight);

                // вечер: свой час и своя лампа у каждой комнаты; где комнаты мельче пикселя — ровный средний тон, без мерцания
                half on = saturate((_PoshtNight - lerp(0.2, 0.95, saturate(who / max(_Lit, 0.01)))) * 8.0) * step(who, _Lit);
                half3 bulb = hue < 0.55 ? half3(1.0, 0.62, 0.28) : hue < 0.8 ? half3(1.0, 0.77, 0.48) : hue < 0.95 ? half3(0.86, 0.93, 1.0) : half3(0.42, 0.6, 1.0);
                half3 glow = bulb * on * lerp(0.55, 1.35, frac(who * 17.0));
                float2 fw = fwidth(i.cell);
                glow = lerp(glow, half3(0.95, 0.68, 0.38) * _Lit * _PoshtNight * 0.9, smoothstep(0.45, 0.9, max(fw.x, fw.y)));
                c += glow * win * _Glow;
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(float4 p : POSITION, float3 n : NORMAL) { V o; o.cs = TransformObjectToHClip(p.xyz); o.n = TransformObjectToWorldNormal(n); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
