// Мягкое тёмное пятно под ногами, колёсами и товаром (контактная тень). Рисуется инстансингом (BlobShadows):
// один вызов отрисовки на все пятна. Сила — глобальная _PoshtBlobStrength (по профилю: на LOW — главная тень).
Shader "Posht/BlobShadow"
{
    Properties { _Color ("Цвет", Color) = (0.12, 0.09, 0.07, 1) }
    SubShader
    {
        Tags { "Queue" = "Transparent-50" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Offset -2, -2
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; CBUFFER_END
            float _PoshtBlobStrength;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = i.uv * 2 - 1;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half r = length(i.uv);
                half a = saturate(1 - r);
                a = a * a * (3 - 2 * a);
                a *= _PoshtBlobStrength * _Color.a;
                // в дымке пятно тает вместе с землёй
                a *= ComputeFogIntensity(i.fog);
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
