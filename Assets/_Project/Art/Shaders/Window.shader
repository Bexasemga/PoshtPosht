// Окно дома (2026-12-22): за стеклом видна комната — «interior mapping» без геометрии. Луч взгляда пересекает ящик комнаты
// (3.4 × 3.5 × 3.6 м, сетка в мировых координатах вдоль фасада): пол, потолок, стены, шторы, силуэт мебели; у каждой комнаты свой тон.
// Поверх — стекло: отражение неба и пробы по Френелю, блик солнца. Ночью комнату освещает _EmissionColor (ведёт NightLights).
Shader "Posht/Window"
{
    Properties
    {
        [MainColor] _BaseColor("Стекло", Color) = (0.23,0.34,0.4,1)
        [HDR] _EmissionColor("Свет в комнате", Color) = (0,0,0,1)
        _Smoothness("Гладкость", Range(0,1)) = 0.94
        _Metallic("Metallic", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "Queue" = "Geometry" }
        LOD 300
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _EmissionColor;
            half _Smoothness, _Metallic;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 cs : SV_POSITION; float3 w : TEXCOORD0; half3 n : TEXCOORD1; half fog : TEXCOORD2;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 3);
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD4;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            V vert(A i)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.w = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(o.w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.fog = ComputeFogFactor(o.cs.z);
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            float _PoshtNight;                                             // 0 день … 1 ночь (DayCycle)
            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 P = i.w, N = normalize(i.n), view = GetWorldSpaceNormalizeViewDir(P);
                float dist = distance(P, _WorldSpaceCameraPos);

                // --- комната
                const float3 R = float3(3.4, 3.5, 3.6);
                float3 T = normalize(cross(float3(0, 1, 0), N) + float3(1e-5, 0, 0));
                float2 uv = float2(dot(P, T), P.y - 0.5);
                float2 cell = floor(uv / R.xy), f = uv / R.xy - cell;
                float plane = floor(dot(P, N) * 0.5);                       // у разных домов — разные комнаты
                float id = H21(cell * 1.37 + plane * 7.1), id2 = H21(cell.yx * 2.71 + plane * 3.3);
                float3 d3 = float3(dot(-view, T), -view.y, max(dot(view, N), 0.05));   // z — вглубь
                float3 o3 = float3(f * R.xy, 0);
                float tx = ((d3.x > 0 ? R.x : 0) - o3.x) / (abs(d3.x) < 1e-4 ? 1e-4 : d3.x);
                float ty = ((d3.y > 0 ? R.y : 0) - o3.y) / (abs(d3.y) < 1e-4 ? 1e-4 : d3.y);
                float tz = R.z / d3.z;
                float t = min(tx, min(ty, tz));
                float3 h = o3 + d3 * t;                                      // точка на стене комнаты
                half3 wall = lerp(half3(0.72, 0.60, 0.44), lerp(half3(0.44, 0.56, 0.52), half3(0.66, 0.46, 0.38), id2), step(0.45, id));
                half3 room = wall;
                if (t == ty) room = d3.y > 0 ? half3(0.78, 0.74, 0.66) : lerp(half3(0.34, 0.2, 0.12), half3(0.42, 0.1, 0.09), step(0.5, id2)) * (0.8 + 0.3 * step(0.5, frac(h.x * 2.2)));
                else if (t == tz)
                {
                    // задняя стена: дверь или шкаф, сюзане/картина
                    float2 b = h.xy;
                    float door = step(abs(b.x - lerp(0.8, 2.6, id2)), 0.45) * step(b.y, 2.1);
                    room = lerp(room, half3(0.26, 0.15, 0.08), door);
                    float2 pc = abs(b - float2(lerp(2.5, 0.9, id2), 1.75));
                    float pic = step(pc.x, 0.5) * step(pc.y, 0.38);
                    float ring = step(0.5, frac(length((b - float2(lerp(2.5, 0.9, id2), 1.75)) * float2(1, 1.2)) * 6));
                    room = lerp(room, lerp(half3(0.5, 0.08, 0.1), half3(0.85, 0.72, 0.4), ring), pic);
                }
                // шкаф у боковой стены, стол по центру — тёмные силуэты
                float3 tb = o3 + d3 * ((1.9 - o3.z) / d3.z);
                float tab = step((1.9 - o3.z) / d3.z, t) * step(abs(tb.x - 1.7 - (id - 0.5)), 0.62) * step(tb.y, 0.8);
                room = lerp(room, half3(0.3, 0.18, 0.1), tab);
                float depthK = saturate(h.z / R.z);
                room *= lerp(1.0, 0.55, depthK) * (0.75 + 0.25 * saturate(h.y / R.y));

                // шторы у стекла: по бокам, складками; у части окон задёрнуты
                float open = lerp(0.16, 0.42, frac(id * 7.3));
                float side = min(f.x, 1 - f.x);
                float cur = id2 > 0.82 ? 1 : 1 - smoothstep(open - 0.01, open + 0.01, side);
                half3 cloth = id > 0.6 ? half3(0.82, 0.76, 0.66) : id > 0.3 ? half3(0.62, 0.28, 0.24) : half3(0.36, 0.5, 0.46);
                float fold = 0.72 + 0.28 * sin(uv.x * 42 + sin(uv.y * 1.7) * 0.6);
                fold = lerp(fold, 0.8, saturate(dist / 45));

                Light L = GetMainLight(TransformWorldToShadowCoord(P));
                half3 sky = SampleSH(N);
                half3 lampC = _EmissionColor.rgb;
                // вечером свет зажигают в разных комнатах: у каждой свой час и свой оттенок (лампа, люстра, белая, телевизор)
                float who = H21(cell * 3.17 + plane * 5.9), hue = H21(cell.yx * 4.3 + plane * 1.7);
                // решётки базара, медресе и мечети — только тёплый свет: телевизора за ними нет
                float mono = max(step(length(P.xz), 48.0), max(step(abs(P.x), 46.0) * step(abs(P.z + 120.0), 30.0), step(length(P.xz - float2(70, -122)), 34.0)));
                hue = lerp(hue, hue * 0.77, mono);
                half lit = saturate((_PoshtNight - lerp(0.25, 0.95, who * 2.2)) * 8.0) * step(who, 0.42);
                half3 bulb = hue < 0.5 ? half3(1.0, 0.62, 0.28) : hue < 0.78 ? half3(1.0, 0.76, 0.46) : hue < 0.93 ? half3(0.86, 0.93, 1.0) : half3(0.42, 0.6, 1.0);
                lampC = max(lampC, bulb * lit * lerp(1.1, 2.2, frac(who * 17.0)));
                half sun = saturate(dot(N, L.direction)) * L.shadowAttenuation;
                half3 dayIn = sky * 0.34 + L.color * sun * 0.12 * (1 - depthK * 0.6);
                half3 inside = room * (dayIn + lampC * lerp(1.0, 0.55, depthK) * lerp(0.75, 1.25, id));
                half3 curtain = cloth * fold * (sky * 0.5 + L.color * sun * 0.3 + lampC * 0.62);
                inside = lerp(inside, curtain, cur);
                // далеко комнаты уходят в средний тон — без мерцания
                half3 avg = lerp(half3(0.35, 0.3, 0.24), cloth, 0.35) * (dayIn + lampC * 0.8);
                inside = lerp(inside, avg, smoothstep(50, 130, dist));

                // --- стекло
                half NoV = saturate(dot(N, view));
                half fres = 0.05 + 0.95 * pow(1 - NoV, 5);
                float2 warp = float2(sin(uv.x * 3.1 + uv.y * 1.3), sin(uv.y * 2.3 - uv.x)) * 0.012;    // старое стекло чуть волнистое
                half3 Ng = normalize(N + T * warp.x + float3(0, warp.y, 0));
                half3 refl = GlossyEnvironmentReflection(reflect(-view, Ng), P, 1 - _Smoothness, 1.0h, GetNormalizedScreenSpaceUV(i.cs));
                half3 H = normalize(L.direction + view);
                half spec = pow(saturate(dot(Ng, H)), 900) * 14 * L.shadowAttenuation;
                half3 c = inside * (1 - fres) * lerp(half3(1, 1, 1), _BaseColor.rgb * 2.2, 0.35) + refl * saturate(fres + 0.1) + L.color * spec;
                c = MixFog(c, InitializeInputDataFog(float4(P, 1), i.fog));
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.pos.xyz), TransformObjectToWorldNormal(i.n), _LightDirection)));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.pos.xyz); }
            half frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; half3 n : TEXCOORD0; };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); o.cs = TransformObjectToHClip(i.pos.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.n);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
