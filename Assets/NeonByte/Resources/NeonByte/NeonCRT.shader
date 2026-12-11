// NEON BYTE screen shader: crisp pixel upscaling (sharp bilinear), neon glow, scanlines,
// a touch of CRT curvature, vignette and chromatic aberration for glitch moments.
Shader "NeonByte/CRT"
{
    Properties
    {
        _MainTex ("Canvas", 2D) = "black" {}
        _GlowTex ("Glow", 2D) = "black" {}
        _GlowStrength ("Glow Strength", Float) = 1.25
        _Scanline ("Scanline Strength", Range(0, 1)) = 0.22
        _Vignette ("Vignette", Range(0, 1)) = 0.32
        _Curvature ("Curvature", Range(0, 0.2)) = 0.035
        _Chroma ("Chromatic Offset (canvas px)", Float) = 0.25
        _PixelScale ("Screen px per canvas px", Float) = 4
        _CanvasSize ("Canvas Size", Vector) = (480, 270, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "NeonCRT"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_GlowTex);
            SAMPLER(sampler_GlowTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _GlowTex_ST;
                float _GlowStrength;
                float _Scanline;
                float _Vignette;
                float _Curvature;
                float _Chroma;
                float _PixelScale;
                float4 _CanvasSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            // Sharp bilinear: hard pixel edges with only a pixel-wide blend, so non-integer scales stay crisp.
            float2 SharpUV(float2 uv)
            {
                float2 texel = uv * _CanvasSize.xy;
                float2 floored = floor(texel);
                float2 s = texel - floored;
                float scale = max(_PixelScale, 1.0);
                float regionRange = 0.5 - 0.5 / scale;
                float2 centerDist = s - 0.5;
                float2 f = (centerDist - clamp(centerDist, -regionRange, regionRange)) * scale + 0.5;
                return (floored + f) / _CanvasSize.xy;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float2 cc = uv - 0.5;
                float r2 = dot(cc, cc);
                uv = 0.5 + cc * (1.0 + _Curvature * r2 * 4.0);
                // Outside the curved glass: the palette's Void color (#07060F) expressed in linear space.
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    return half4(0.0021, 0.0018, 0.0048, 1.0);

                float2 suv = SharpUV(uv);
                float off = _Chroma / _CanvasSize.x;
                half3 col;
                col.r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, SharpUV(uv + float2(off, 0.0))).r;
                col.g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, suv).g;
                col.b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, SharpUV(uv - float2(off, 0.0))).b;

                half3 glow = SAMPLE_TEXTURE2D(_GlowTex, sampler_GlowTex, uv).rgb;
                col += glow * _GlowStrength;

                // Scanlines: darken the lower part of every canvas pixel row.
                float row = frac(uv.y * _CanvasSize.y);
                float scan = 1.0 - _Scanline * smoothstep(0.55, 1.0, row) * saturate((_PixelScale - 1.5) / 1.5);
                float vig = 1.0 - _Vignette * saturate(r2 * 2.2);
                col *= scan * vig;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
