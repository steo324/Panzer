// Gelaende (Unity-Terrain, 4 Bodenarten). Ersetzt "Universal Render Pipeline/Terrain/Lit", weil das in der Ferne
// eine glatte, gleichfoermige Flaeche zeigt und die Textur-Kacheln sich sichtbar wiederholen.
//  - Jede Bodenart wird in zwei Groessen gelesen und mit der Entfernung ueberblendet (gegen das Kachelmuster).
//  - Grossflaechige Helligkeits- und Farbflecken im Weltraum (Feuchte, Duenger, Sonnenbrand) - auch weit weg sichtbar.
//  - Steile Hangstuecke bekommen offene Erde (Bodenart 2), Uebergaenge folgen der Hoehenmaske (Steine vor Gras).
// Erwartet vom Terrain: _Control, _Splat0-3, _Normal0-3, _Mask0-3, _SplatN_ST, _DiffuseRemapScaleN, _NormalScaleN.
// Terrain.drawInstanced muss aus sein (die Hoehen kommen aus dem Netz).
Shader "PanzerSim/Gelaende"
{
    Properties
    {
        [HideInInspector] _Control ("Control", 2D) = "red" {}
        [HideInInspector] _Splat0 ("Layer 0", 2D) = "grey" {}
        [HideInInspector] _Splat1 ("Layer 1", 2D) = "grey" {}
        [HideInInspector] _Splat2 ("Layer 2", 2D) = "grey" {}
        [HideInInspector] _Splat3 ("Layer 3", 2D) = "grey" {}
        [HideInInspector] _Normal0 ("Normal 0", 2D) = "bump" {}
        [HideInInspector] _Normal1 ("Normal 1", 2D) = "bump" {}
        [HideInInspector] _Normal2 ("Normal 2", 2D) = "bump" {}
        [HideInInspector] _Normal3 ("Normal 3", 2D) = "bump" {}
        [HideInInspector] _Mask0 ("Mask 0", 2D) = "grey" {}
        [HideInInspector] _Mask1 ("Mask 1", 2D) = "grey" {}
        [HideInInspector] _Mask2 ("Mask 2", 2D) = "grey" {}
        [HideInInspector] _Mask3 ("Mask 3", 2D) = "grey" {}
        [HideInInspector] _MainTex ("BaseMap", 2D) = "grey" {}
        [HideInInspector] _BaseColor ("Main Color", Color) = (1,1,1,1)
        _Macro ("Grossflecken", Range(0, 1)) = 1
        _Slope ("Erde an Hangen", Range(0, 1)) = 1
        _Detail ("Relief und Uebergaenge", Float) = 1
        _GrassMask ("Welche Bodenarten Wiese sind", Vector) = (1, 0, 0, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    struct Attributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float2 uv : TEXCOORD0;
    };
    ENDHLSL

    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "TerrainCompatible" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Control); SAMPLER(sampler_Control);
            TEXTURE2D(_Splat0); SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1); TEXTURE2D(_Splat2); TEXTURE2D(_Splat3);
            TEXTURE2D(_Normal0); TEXTURE2D(_Normal1); TEXTURE2D(_Normal2); TEXTURE2D(_Normal3);
            TEXTURE2D(_Mask0); TEXTURE2D(_Mask1); TEXTURE2D(_Mask2); TEXTURE2D(_Mask3);

            CBUFFER_START(UnityPerMaterial)
                float4 _Control_ST;
                float4 _Splat0_ST, _Splat1_ST, _Splat2_ST, _Splat3_ST;
                half4 _DiffuseRemapScale0, _DiffuseRemapScale1, _DiffuseRemapScale2, _DiffuseRemapScale3;
                half _NormalScale0, _NormalScale1, _NormalScale2, _NormalScale3;
                half _Macro, _Slope, _Detail;
                half4 _GrassMask;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 posWS : TEXCOORD1;
                float3 nWS : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.nWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash2(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), d = Hash2(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Bodenart in zwei Massstaeben: nah = Originalkachel, fern = 3,7-mal groesser und leicht gedreht.
            // Ab 160 m nur noch der ferne Massstab und keine Maske (spart die Haelfte der Texturzugriffe).
            // Gradienten vorab, damit die Mip-Stufen an der Verzweigung stimmen.
            static const float2x2 ROT = float2x2(0.8, -0.6, 0.6, 0.8);
            #define UVS(N) \
                float2 uvN##N = i.uv * _Splat##N##_ST.xy + _Splat##N##_ST.zw; \
                float2 uvF##N = mul(ROT, uvN##N) * 0.27 + 0.37; \
                float2 dxN##N = dUVx * _Splat##N##_ST.xy, dyN##N = dUVy * _Splat##N##_ST.xy; \
                float2 dxF##N = mul(ROT, dxN##N) * 0.27, dyF##N = mul(ROT, dyN##N) * 0.27;
            #define FAR(N) SAMPLE_TEXTURE2D_GRAD(_Splat##N, sampler_Splat0, uvF##N, dxF##N, dyF##N).rgb
            #define NEAR(N) SAMPLE_TEXTURE2D_GRAD(_Splat##N, sampler_Splat0, uvN##N, dxN##N, dyN##N).rgb
            #define MASK(N) SAMPLE_TEXTURE2D_GRAD(_Mask##N, sampler_Splat0, uvN##N, dxN##N, dyN##N)

            half4 frag(Varyings i) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - i.posWS;
                float dist = length(toCam);
                half farMix = saturate((dist - 12.0) / 90.0) * 0.55 + 0.15;
                half nearFade = saturate(1.0 - (dist - 40.0) / 110.0);
                float2 dUVx = ddx(i.uv), dUVy = ddy(i.uv);

                half4 ctl = SAMPLE_TEXTURE2D(_Control, sampler_Control, i.uv);
                float3 N0 = normalize(i.nWS);

                UVS(0) UVS(1) UVS(2) UVS(3)
                half3 c0, c1, c2, c3;
                half4 m0 = half4(0, 1, 0.5, 0.3), m1 = m0, m2 = m0, m3 = m0;
                bool nearZone = dist <= 160.0;
                UNITY_BRANCH
                if (!nearZone)
                {
                    c0 = FAR(0); c1 = FAR(1); c2 = FAR(2); c3 = FAR(3);
                }
                else
                {
                    c0 = lerp(NEAR(0), FAR(0), farMix); c1 = lerp(NEAR(1), FAR(1), farMix);
                    c2 = lerp(NEAR(2), FAR(2), farMix); c3 = lerp(NEAR(3), FAR(3), farMix);
                    m0 = MASK(0); m1 = MASK(1); m2 = MASK(2); m3 = MASK(3);
                }
                c0 *= _DiffuseRemapScale0.rgb; c1 *= _DiffuseRemapScale1.rgb; c2 *= _DiffuseRemapScale2.rgb; c3 *= _DiffuseRemapScale3.rgb;

                // Erde an steilen Hangen (nur dort, wo Wiese liegt), fleckig
                half steep = saturate((0.86 - N0.y) / 0.14) * _Slope;
                steep *= 0.4 + 0.6 * VNoise(i.posWS.xz * 0.09);
                half grass = dot(ctl, _GrassMask);
                ctl.b += grass * steep * 0.6;
                ctl *= 1.0 - _GrassMask * steep * 0.6;

                // Hoehenmaske (nur nah): Uebergaenge zwischen Bodenarten folgen Steinen/Klumpen statt einer weichen Mischung
                half4 w = ctl;
                if (_Detail > 0.5 && nearZone)
                {
                    half4 hw = ctl * (half4(m0.b, m1.b, m2.b, m3.b) + 0.05);
                    half mx = max(max(hw.r, hw.g), max(hw.b, hw.a)) - 0.22;
                    w = max(hw - mx, 0.0);
                }
                w /= max(dot(w, 1.0), 1e-4);

                half3 albedo = c0 * w.r + c1 * w.g + c2 * w.b + c3 * w.a;
                half ao = lerp(1.0, m0.g * w.r + m1.g * w.g + m2.g * w.b + m3.g * w.a, 0.8);
                half smooth = (m0.a * w.r + m1.a * w.g + m2.a * w.b + m3.a * w.a) * 0.3;

                // Grossflecken: Helligkeit und Farbe aendern sich ueber 30-400 m
                float2 p = i.posWS.xz;
                half macro = VNoise(p * 0.0045) * 0.5 + VNoise(p * 0.017 + 17.3) * 0.33 + VNoise(p * 0.06 + 41.1) * 0.17;
                half hueN = VNoise(p * 0.0031 + 93.7);
                half3 macroTint = lerp(half3(0.86, 0.95, 0.84), half3(1.12, 1.04, 0.86), hueN);
                half bright = lerp(0.82, 1.14, macro);
                half grassW = dot(w, _GrassMask);
                albedo *= lerp(1.0, macroTint * bright, _Macro * lerp(0.45, 1.0, grassW));

                // Normale: Bodenrelief nah, in der Ferne nur noch das Gelaende selbst
                float3 nWS = N0;
                UNITY_BRANCH
                if (_Detail > 0.5 && nearFade > 0.0)
                {
                    half3 nt = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal0, sampler_Splat0, uvN0, dxN0, dyN0), _NormalScale0) * w.r
                             + UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal1, sampler_Splat0, uvN1, dxN1, dyN1), _NormalScale1) * w.g
                             + UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal2, sampler_Splat0, uvN2, dxN2, dyN2), _NormalScale2) * w.b
                             + UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal3, sampler_Splat0, uvN3, dxN3, dyN3), _NormalScale3) * w.a;
                    nt.xy *= nearFade;
                    float3 T = normalize(cross(N0, float3(0, 0, 1)));
                    float3 B = cross(T, N0);
                    nWS = normalize(T * nt.x + B * nt.y + N0 * max(nt.z, 0.05));
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = i.posWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = nWS;
                inputData.viewDirectionWS = toCam / max(dist, 1e-3);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.posWS);
                inputData.fogCoord = i.fog;
                inputData.bakedGI = SampleSH(nWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                s.specular = 0;
                s.smoothness = smooth;
                s.occlusion = ao;
                s.normalTS = half3(0, 0, 1);
                s.alpha = 1;

                half4 col = UniversalFragmentPBR(inputData, s);
                col.rgb = MixFog(col.rgb, i.fog);
                return half4(col.rgb, 1);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(Attributes v) : SV_POSITION
            {
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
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
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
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
            struct V2 { float4 positionCS : SV_POSITION; float3 nWS : TEXCOORD0; };
            V2 vert(Attributes v)
            {
                V2 o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.nWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(V2 i) : SV_Target { return half4(NormalizeNormalPerPixel(i.nWS), 0); }
            ENDHLSL
        }
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
