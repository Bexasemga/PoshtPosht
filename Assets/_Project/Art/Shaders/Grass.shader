// Трава газонов: травинки-треугольники (меш участка), цвет от корня к кончику, пятна посуше,
// ветер — порывы бегут по миру (кончик качается сильнее корня). Тени принимает, сама не отбрасывает.
// Цвет вершины: r — высота по травинке 0..1, g — случайное число травинки.
Shader "Posht/Grass"
{
    Properties
    {
        _Root ("Корень", Color) = (0.17, 0.27, 0.09, 1)
        _Tip ("Кончик", Color) = (0.52, 0.66, 0.24, 1)
        _Dry ("Посуше", Color) = (0.66, 0.62, 0.3, 1)
        _Wind ("Ветер", Float) = 0.12
        [NoScaleOffset] _Plan ("План земли (B — газон)", 2D) = "white" {}
        _UsePlan ("Резать по плану", Float) = 0
        _PlanSize ("Размер плана, м", Float) = 320
        _PlanCenter ("Середина плана", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PoshtSeason.hlsl"
            #include "PoshtCloudShadow.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Root, _Tip, _Dry; float _Wind, _UsePlan, _PlanSize; float4 _PlanCenter; CBUFFER_END
            TEXTURE2D(_Plan); SAMPLER(sampler_Plan);
            struct A { float4 pos : POSITION; half4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 w : TEXCOORD0; half3 hr : TEXCOORD1; float fog : TEXCOORD2; };

            V vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                float h = i.col.r;
                if (_UsePlan > 0.5)
                {
                    // газон кончается там же, где на земле: травинки у края ниже, за краем — под землёй
                    float lawn = SAMPLE_TEXTURE2D_LOD(_Plan, sampler_Plan, (w.xz - _PlanCenter.xz) / _PlanSize + 0.5, 0).b;
                    float grow = smoothstep(0.42, 0.85, lawn);
                    float path = frac(sin(dot(floor(w.xz * 0.5), float2(127.1, 311.7))) * 43758.5);
                    w.y = lerp(-0.12, w.y * lerp(0.7, 1.15, path), grow);
                }
                // цветы луга — весной; к лету редеют, осенью и зимой их нет. Зимой трава полегла
                float keep = i.col.b > 0.05 ? 1 - _PoshtSeason.y * step(0.35, i.col.g) - _PoshtSeason.z - _PoshtSeason.w : 1 - _PoshtSeason.w * 0.75 - _PoshtSeason.z * 0.2;
                w.y -= h * 0.45 * (1 - saturate(keep));
                float ph = dot(w.xz, float2(0.35, 0.27)) + i.col.g * 6.2832;
                float gust = sin(_Time.y * 1.7 + ph) * 0.55 + sin(_Time.y * 0.6 + w.x * 0.06 + w.z * 0.04) * 0.45;
                gust = gust * WindGain() + WindGust(w.xz) * 1.4;
                float bend = _Wind * h * h;
                w.xz += float2(0.8, 0.45) * gust * bend;
                w.y -= abs(gust) * bend * 0.3;
                o.w = w;
                o.pos = TransformWorldToHClip(w);
                o.hr = half3(h, i.col.g, i.col.b);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float2 cell = floor(i.w.xz * 0.6);
                float n = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                float n2 = frac(sin(dot(floor(i.w.xz * 0.17), float2(39.346, 11.135))) * 24634.6345);
                half3 tip = lerp(_Tip.rgb, _Dry.rgb, saturate((n2 - 0.62) * 2.5) * 0.7);
                tip *= lerp(0.88, 1.08, i.hr.y);
                half3 root = _Root.rgb;
                tip = lerp(tip, half3(0.62, 0.56, 0.24), _PoshtSeason.y * saturate(0.25 + n2 * 0.7));
                tip = lerp(tip, lerp(half3(0.66, 0.50, 0.20), half3(0.46, 0.44, 0.17), n2), _PoshtSeason.z * 0.85);
                tip = lerp(tip, half3(0.52, 0.44, 0.28), _PoshtSeason.w * 0.9);
                root = lerp(root, half3(0.26, 0.22, 0.09), saturate(_PoshtSeason.y * 0.35 + _PoshtSeason.z * 0.7 + _PoshtSeason.w));
                half3 col = lerp(root, tip, i.hr.x) * lerp(0.92, 1.05, n);
                if (i.hr.z > 0.05)      // полевые цветы: b вершины — вид
                {
                    tip = i.hr.z < 0.3 ? half3(0.95, 0.94, 0.88) : i.hr.z < 0.55 ? half3(0.95, 0.76, 0.12) : i.hr.z < 0.8 ? half3(0.86, 0.14, 0.09) : half3(0.5, 0.36, 0.78);
                    col = tip * lerp(0.8, 1.0, n);
                }
                half3 N = half3(0, 1, 0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.w)); sun.color *= PoshtCloudShadow(i.w);
                half sh = sun.shadowAttenuation;
                half3 light = sun.color * sh * (0.6 + 0.4 * saturate(dot(N, sun.direction))) + SampleSH(N);
                // просвет кончиков против солнца
                float3 Vd = normalize(_WorldSpaceCameraPos - i.w);
                half back = pow(saturate(dot(-Vd, sun.direction)), 4) * i.hr.x * sh * 0.5;
                col = col * light * lerp(0.6, 1.0, i.hr.x) + tip * sun.color * back;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
