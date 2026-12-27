Shader "GheTenLua/PlushVelvetFur"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.95, 0.72, 0.76, 1)
        _FuzzColor ("Fuzz Rim Color", Color) = (1, 0.96, 0.94, 1)
        _FuzzStrength ("Fuzz Rim Strength", Range(0, 1.5)) = 0.85
        _FuzzPower ("Fuzz Rim Power", Range(0.8, 5.0)) = 1.95
        _FurScale ("Micro-Fur Density", Range(8, 120)) = 44.0
        _FurGrain ("Micro-Fur Grain", Range(0, 0.35)) = 0.14
        _Wrap ("Soft Plush Light Wrap", Range(0, 1)) = 0.62
        _Smoothness ("Smoothness", Range(0, 1)) = 0.05
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _FuzzColor;
            half _FuzzStrength;
            half _FuzzPower;
            half _FurScale;
            half _FurGrain;
            half _Wrap;
            half _Smoothness;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
        };

        struct Varyings
        {
            float4 positionHCS : SV_POSITION;
            float3 positionWS  : TEXCOORD0;
            float3 normalWS    : TEXCOORD1;
            float3 positionOS  : TEXCOORD2;
        };

        float hash31(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        float noise3D(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);

            float n000 = hash31(i + float3(0, 0, 0));
            float n100 = hash31(i + float3(1, 0, 0));
            float n010 = hash31(i + float3(0, 1, 0));
            float n110 = hash31(i + float3(1, 1, 0));
            float n001 = hash31(i + float3(0, 0, 1));
            float n101 = hash31(i + float3(1, 0, 1));
            float n011 = hash31(i + float3(0, 1, 1));
            float n111 = hash31(i + float3(1, 1, 1));

            float nx00 = lerp(n000, n100, f.x);
            float nx10 = lerp(n010, n110, f.x);
            float nx01 = lerp(n001, n101, f.x);
            float nx11 = lerp(n011, n111, f.x);
            float nxy0 = lerp(nx00, nx10, f.y);
            float nxy1 = lerp(nx01, nx11, f.y);
            return lerp(nxy0, nxy1, f.z);
        }

        Varyings PlushVert(Attributes IN)
        {
            Varyings OUT;
            VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
            VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
            OUT.positionHCS = posInputs.positionCS;
            OUT.positionWS  = posInputs.positionWS;
            OUT.normalWS    = normInputs.normalWS;
            OUT.positionOS  = IN.positionOS.xyz;
            return OUT;
        }

        half4 PlushFrag(Varyings IN) : SV_Target
        {
            float3 N = normalize(IN.normalWS);
            float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

            // Multi-octave seamless 3D micro-fleece texture (soft cotton/plush fibers, zero UV seams!)
            float3 furCoord = IN.positionOS * _FurScale;
            float fFine = noise3D(furCoord);
            float fCoarse = noise3D(furCoord * 0.36 + float3(7.1, 13.7, 5.3));
            float fTuft = noise3D(furCoord * 0.16 + float3(2.4, 5.9, 11.2));
            float furPattern = fFine * 0.50 + fCoarse * 0.32 + fTuft * 0.18;

            // Soft micro-fuzz normal perturbation so light scatters gently across plush pile!
            float3 microN = normalize(N + float3(
                noise3D(furCoord + float3(2.3, 0, 0)) - 0.5,
                noise3D(furCoord + float3(0, 2.3, 0)) - 0.5,
                noise3D(furCoord + float3(0, 0, 2.3)) - 0.5
            ) * 0.32);

            half grainMod = 1.0h + (half(furPattern) - 0.5h) * (_FurGrain * 2.2h);
            half3 albedo = _BaseColor.rgb * grainMod;

            // Works in BOTH Universal2D (fallback studio key light aligned with view-top) AND UniversalForward!
            Light mainLight = GetMainLight();
            float hasMain = step(0.01, dot(mainLight.color, mainLight.color));
            float3 viewRight = normalize(cross(float3(0.0, 1.0, 0.0), V));
            float3 studioKeyDir = normalize(V * 0.52 + float3(0.0, 0.76, 0.0) + viewRight * 0.38);
            float3 lightDir = normalize(lerp(studioKeyDir, mainLight.direction, hasMain));
            half3 lightCol = lerp(half3(1.0h, 0.96h, 0.90h), mainLight.color, half(hasMain));

            // Soft wrap-around cotton diffuse (no harsh plastic terminator!)
            float NdotL = dot(microN, lightDir);
            float wrapped = saturate((NdotL + _Wrap) / (1.0 + _Wrap));
            // Cozy warm-lavender shadow bounce + soft hemisphere sky/ground gradient
            float hemi = saturate(N.y * 0.5 + 0.5);
            half3 shadowTint = albedo * lerp(half3(0.62h, 0.56h, 0.68h), half3(0.84h, 0.80h, 0.88h), half(hemi));
            half3 litBody = lerp(shadowTint, albedo * lightCol * 1.06h, half(wrapped));

            // SIGNATURE VELVET PEACH-FUZZ BACKLIT RIM — makes the character look irresistibly soft & fuzzy!
            float ndotv = saturate(dot(N, V));
            float fresnel = pow(1.0 - ndotv, _FuzzPower);
            float fuzzFiber = 0.68 + 0.64 * furPattern;
            half3 fuzzTint = lerp(albedo * 1.32h + half3(0.22h, 0.20h, 0.18h), _FuzzColor.rgb, 0.55h);
            half3 rimGlow = fuzzTint * half(fresnel * fuzzFiber * _FuzzStrength * (0.48 + 0.52 * wrapped));

            // Subtle soft cotton subsurface sheen on lit cheeks/belly
            float softSheen = pow(saturate(1.0 - abs(ndotv - 0.35)), 3.0) * 0.10 * wrapped;
            half3 finalCol = litBody + rimGlow + _FuzzColor.rgb * half(softSheen);
            return half4(saturate(finalCol), 1.0h);
        }
        ENDHLSL

        // Pass 1: Used when URP Renderer2D is active (default in this project!)
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex PlushVert
            #pragma fragment PlushFrag
            ENDHLSL
        }

        // Pass 2: Used when URP 3D Forward Renderer is active
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex PlushVert
            #pragma fragment PlushFrag
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
