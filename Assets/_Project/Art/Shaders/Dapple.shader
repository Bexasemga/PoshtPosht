// Пятнистый свет под навесами, айванами и деревьями: солнечные «зайчики» сквозь ткань и листву.
// Квады на земле склеены в один меш (один вызов отрисовки). В uv2.x — высота кроны/навеса над землёй:
// пятна сдвигаются от неё вдоль солнца и следуют за ним при смене времени суток; низкое солнце — слабее.
// Цвет вершины — оттенок (ткань навеса окрашивает свет). Сила — глобальная _PoshtDapple.
Shader "Posht/Dapple"
{
    Properties { _MainTex ("Пятна", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent-40" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Offset -2, -2
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; CBUFFER_END
            float _PoshtDapple;
            float4 _PoshtSunDir, _PoshtSunColor;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; half4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; float fog : TEXCOORD1; float2 wxz : TEXCOORD2; };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                float3 s = normalize(_PoshtSunDir.xyz + float3(0, 1e-3, 0));
                // пятно, отброшенное отверстием на высоте h, ложится на землю со сдвигом −h·s.xz/s.y
                float h = i.uv2.x;
                float2 shift = -s.xz / max(s.y, 0.25) * h;
                w.xz += shift;
                o.wxz = w.xz - shift;
                o.pos = TransformWorldToHClip(w);
                o.uv = i.uv;
                o.col = i.col * saturate(s.y * 2.5);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half spots = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.wxz * 0.22).r;
                half2 e = abs(i.uv * 2 - 1);
                half edge = saturate((1 - max(e.x, e.y)) * 4);   // мягкий край квада
                half3 c = spots * edge * i.col.rgb * i.col.a * _PoshtSunColor.rgb * _PoshtDapple;
                return half4(c * ComputeFogIntensity(i.fog), 1);
            }
            ENDHLSL
        }
    }
}
