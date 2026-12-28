// Мокрые следы (Graphics/Atmosphere/WetPrints): подошва, шина, копыто и круги по воде. Кадр умножается на альфу (мокрый камень темнее),
// сверху добавляется отражение. Сохнет от краёв и пятнами. Поэтому след одинаково верен на солнце, в тени и ночью: свет уже лежит в кадре.
Shader "Posht/WetPrint"
{
    SubShader
    {
        Tags { "Queue" = "Transparent-55" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One SrcAlpha, Zero One
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float _PoshtPrintNow, _PoshtNight;
            struct A { float3 pos : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; float3 w : TEXCOORD2; };
            V vert(A i)
            {
                V o; o.w = i.pos; o.a = i.a; o.b = i.b;
                o.pos = TransformWorldToHClip(i.pos);
                // накладки дорог и плитки лежат выше коллайдера на сантиметр-три: глубину берём чуть ближе к камере, место на экране прежнее
                float4 near = TransformWorldToHClip(i.pos + normalize(_WorldSpaceCameraPos - i.pos) * 0.06);
                o.pos.z = near.z / near.w * o.pos.w;
                if (_PoshtPrintNow - i.a.w > i.b.y || i.b.x <= 0) o.pos = float4(0, 0, -10, 1);      // высох или пуст
                return o;
            }
            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + 1), f.x), f.y);
            }
            float Oval(float2 p, float2 c, float2 r) { p = (p - c) / r; return 1 - dot(p, p); }
            half4 frag(V i) : SV_Target
            {
                float2 q = i.a.xy; float kind = i.a.z, age = saturate((_PoshtPrintNow - i.a.w) / i.b.y), power = i.b.x;
                float3 view = normalize(_WorldSpaceCameraPos - i.w);
                half fres = 0.05 + 0.95 * pow(1 - saturate(view.y), 4);
                half night = lerp(1.0, 0.16, saturate(_PoshtNight));
                if (kind > 2.5)
                {   // круги от шага: два кольца разбегаются и гаснут
                    float r = length(q), a1 = 0, sgn = 0;
                    for (int k = 0; k < 2; k++) { float d = r - (age - k * 0.16) * 0.95; float g = exp(-d * d * 260) * step(k * 0.16, age); a1 += g; sgn += g * sign(d); }
                    a1 *= (1 - age) * (1 - age) * power * saturate((1 - r) * 6);
                    half3 env = GlossyEnvironmentReflection(reflect(-view, normalize(float3(q.x * sgn * 0.35, 1, q.y * sgn * 0.35))), i.w, 0.1h, 1.0h) * night;
                    return half4(env * a1 * 0.8, 1 - a1 * 0.3);
                }
                float s;
                if (kind < 0.5)
                {   // подошва: носок, пятка и перемычка; поперечный рисунок
                    s = max(Oval(q, float2(0, 0.38), float2(0.95, 0.60)), max(Oval(q, float2(0, -0.66), float2(0.74, 0.34)), Oval(q, float2(0.12, -0.2), float2(0.5, 0.5)) * 0.8));
                    s -= 0.22 * smoothstep(0.55, 0.85, abs(frac(q.y * 7) * 2 - 1));
                }
                else if (kind < 1.5)
                {   // шина: полоса с ёлочкой
                    float along = (i.b.w + q.y * i.b.z) / 0.055;
                    s = 1 - q.x * q.x * 1.05 - 0.35 * smoothstep(0.5, 0.8, abs(frac(along + abs(q.x) * 0.8) * 2 - 1));
                }
                else s = Oval(q, 0, 0.95) - 1.2 * saturate(Oval(q, float2(0, -0.55), float2(0.42, 0.75)));   // подкова
                float blot = VN(i.w.xz * 38) * 0.65 + VN(i.w.xz * 9) * 0.35;
                float dry = age * age * 1.2 + (1 - power) * 0.25;
                float a = smoothstep(0.0, 0.28, s + 0.4 - dry - (blot - 0.35) * 0.6) * saturate(power * 2 + 0.1) * saturate((1 - age) * 2.5);
                a *= saturate(1.5 - distance(i.w, _WorldSpaceCameraPos) / 22);
                half3 env = GlossyEnvironmentReflection(reflect(-view, float3(0, 1, 0)), i.w, 0.22h, 1.0h) * night;
                // отражение слабее потемнения: иначе на светлом камне в полдень одно гасит другое и следа не видно
                return half4(env * fres * a * 0.16, 1 - 0.62 * a);
            }
            ENDHLSL
        }
    }
}
