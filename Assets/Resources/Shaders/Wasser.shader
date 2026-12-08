// Fluesse, Baeche, Kanaele und Teiche: dunkles Wasser mit bewegten Wellen (Normalen aus Rauschen, ohne Textur),
// Fresnel-Spiegelung des Himmels (Reflexionssonde) und Sonnenglanz. Kein Durchsehen (undurchsichtig, billig).
Shader "PanzerSim/Wasser"
{
    Properties
    {
        _Deep ("Tiefes Wasser", Color) = (0.05, 0.11, 0.12, 1)
        _Shallow ("Flaches Wasser", Color) = (0.12, 0.20, 0.18, 1)
        _WaveScale ("Wellengroesse", Float) = 0.22
        _WaveStrength ("Wellenstaerke", Float) = 0.35
        _Flow ("Stroemung", Vector) = (0.25, 0.08, 0, 0)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _Deep, _Shallow;
        float _WaveScale, _WaveStrength;
        float4 _Flow;
    CBUFFER_END

    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

    float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
    float Noise(float2 p)
    {
        float2 i = floor(p), f = frac(p);
        float2 u = f * f * (3.0 - 2.0 * f);
        return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
    }
    float Waves(float2 p)
    {
        float t = _Time.y;
        return Noise(p + _Flow.xy * t) * 0.55 + Noise(p * 2.3 - _Flow.yx * t * 1.7) * 0.3 + Noise(p * 5.1 + float2(t * 0.6, -t * 0.4)) * 0.15;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float fog : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                // Wellen-Normale aus dem Rauschfeld (Ableitung per Differenzen)
                float2 p = i.posWS.xz * _WaveScale;
                float e = 0.15;
                float h0 = Waves(p), hx = Waves(p + float2(e, 0)), hz = Waves(p + float2(0, e));
                float3 n = normalize(float3(-(hx - h0) / e * _WaveStrength, 1.0, -(hz - h0) / e * _WaveStrength));

                float3 V = normalize(GetWorldSpaceViewDir(i.posWS));
                float fres = pow(1.0 - saturate(dot(n, V)), 5.0) * 0.8 + 0.04;   // Schlick, Wasser F0 ~ 0.02-0.04
                float3 R = reflect(-V, n);
                half3 refl = GlossyEnvironmentReflection(R, 0.22, 1.0) * 0.85;   // etwas unscharf: Wellen brechen das Spiegelbild

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 H = normalize(sun.direction + V);
                float spec = pow(saturate(dot(n, H)), 380.0) * 6.0 * sun.shadowAttenuation;

                half3 body = lerp(_Deep.rgb, _Shallow.rgb, h0 * 0.6) * (0.35 + 0.65 * saturate(sun.direction.y)) * (0.6 + 0.4 * sun.shadowAttenuation);
                half3 col = lerp(body, refl, saturate(fres)) + sun.color * spec;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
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

        // SSAO und Hoehennebel lesen die Tiefe aus diesem Pass
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half4 frag() : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
