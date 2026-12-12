// Draws one eye's RenderTexture on the pre-distorted lens mesh built by StereoCompositor, or the
// mono view on a full-screen quad. The mesh carries the barrel-distorted UVs; vertex alpha fades the
// rim of the circle to black.
// Colour grade (_Grade 0..1, set by StereoCompositor only on Quality.High): exposure, a normalised
// ACES-fit filmic curve blended in by _ToneMix (white stays white, the toe deepens shadows a little),
// a small contrast lift in perceptual space and a mild warm tint. _Vignette darkens the corners and
// is used only for the mono view (the stereo lenses already have a round rim).
// No keywords or variants: the grade is a uniform branch, so _Grade = 0 costs one compare.
Shader "MM806/LensComposite"
{
    Properties
    {
        _MainTex ("Eye Texture", 2D) = "black" {}
        _Grade ("Grade", Range(0, 1)) = 0
        _Vignette ("Vignette", Range(0, 1)) = 0
        _Exposure ("Exposure", Float) = 1.1
        _ToneMix ("Tone Curve Mix", Range(0, 1)) = 0.6
        _Contrast ("Contrast", Float) = 1.06
        _Warmth ("Warmth", Float) = 0.035
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        ZTest Always ZWrite Off Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Grade, _Vignette, _Exposure, _ToneMix, _Contrast, _Warmth;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            // Narkowicz 2015 ACES fit
            half3 Aces(half3 x)
            {
                return saturate((x * (2.51h * x + 0.03h)) / (x * (2.43h * x + 0.59h) + 0.14h));
            }

            half3 Grade(half3 c, float2 uv)
            {
                // filmic curve, normalised so the LDR white point maps to 1
                half3 x = c * _Exposure;
                half white = Aces(half3(_Exposure, _Exposure, _Exposure)).r;
                half3 tone = Aces(x) / max(white, 0.001);
                c = lerp(c, tone, _ToneMix);
                // contrast around mid grey in perceptual (sqrt) space
                half3 p = sqrt(saturate(c));
                p = saturate((p - 0.5h) * _Contrast + 0.5h);
                c = p * p;
                // mild warm tint (roughly luminance neutral)
                c *= half3(1.0h + _Warmth, 1.0h + _Warmth * 0.15h, 1.0h - _Warmth);
                // corner vignette (mono only; 0 for the lenses)
                float2 d = uv - 0.5;
                half v = saturate(dot(d, d) * 2.0);           // 0 centre .. 1 corners
                c *= 1.0h - _Vignette * v * v * (3.0h - 2.0h * v);
                return c;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                UNITY_BRANCH
                if (_Grade > 0.001h) c.rgb = lerp(c.rgb, Grade(c.rgb, i.uv), _Grade);
                c.rgb *= i.color.rgb;
                c.a = i.color.a;
                return c;
            }
            ENDCG
        }
    }
}
