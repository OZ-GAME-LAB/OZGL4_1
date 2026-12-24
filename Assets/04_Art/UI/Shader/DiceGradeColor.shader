// 주사위 그림의 밝기를 보고 등급 색으로 바꿔 그리는 UI 셰이더 (굴림 팝업용).
// 어두운 곳부터 글자·외곽 → 옆면 → 모서리 → 앞면 → 앞면과 윗면 사이 줄 → 윗면 순서로 색을 입힌다. 그림의 도트 모양은 그대로다.
// 색은 DiceRollPopup의 인스펙터에서 정한다.
// 작성자: RMS
Shader "DiceHero/UI/Dice Grade Color"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        _Ink ("Ink", Color) = (0.23, 0.12, 0.2, 1)
        _Outline ("Outline", Color) = (0.4, 0.17, 0.27, 1)
        _Side ("Side", Color) = (0.8, 0.52, 0.57, 1)
        _Edge ("Edge", Color) = (0.9, 0.74, 0.7, 1)
        _Front ("Front", Color) = (0.94, 0.91, 0.86, 1)
        _Ridge ("Ridge", Color) = (0.75, 0.88, 0.82, 1)
        _Top ("Top", Color) = (0.83, 0.95, 0.9, 1)

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _ClipRect;
            fixed4 _Ink, _Outline, _Side, _Edge, _Front, _Ridge, _Top;

            v2f vert(appdata v)
            {
                v2f o;
                o.local = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            // 색은 눈에 보이는 값(감마)으로 섞어야 그림과 같은 색이 나온다
            half3 ToGamma(half3 c)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                c = LinearToGammaSpace(c);
                #endif
                return c;
            }

            half3 ToWorking(half3 c)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
                #endif
                return c;
            }

            half Step(half from, half to, half x)
            {
                return saturate((x - from) / (to - from));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                half3 src = ToGamma(tex.rgb);
                half l = dot(src, half3(0.299, 0.587, 0.114));

                half3 front = ToGamma(_Front.rgb);
                half3 top = ToGamma(_Top.rgb);

                // 숫자 주사위의 윗면은 원본에서 연분홍, 앞면과의 사이 줄은 연보라다. 둘 다 빨강 > 초록이고 줄이 덜 붉다.
                // 굴러가는 주사위의 밝은 정면은 흰색이고 넓어서, 등급 색이 보이도록 앞면 색을 섞는다
                half pink = Step(0.01, 0.04, src.r - src.g);
                half3 topFace = lerp(ToGamma(_Ridge.rgb), top, Step(0.055, 0.09, src.r - src.g));
                half3 bright = lerp(lerp(front, top, 0.45), topFace, pink);

                // 숫자는 원본 주사위(하늘색)에 쓰인 7가지 색의 밝기
                half3 c = ToGamma(_Ink.rgb);
                c = lerp(c, ToGamma(_Outline.rgb), Step(0.186, 0.246, l));
                c = lerp(c, ToGamma(_Side.rgb), Step(0.246, 0.482, l));
                c = lerp(c, ToGamma(_Edge.rgb), Step(0.482, 0.688, l));
                c = lerp(c, front, Step(0.688, 0.804, l));
                c = lerp(c, bright, Step(0.804, 0.89, l));

                fixed4 color = fixed4(ToWorking(c), tex.a) * i.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.local.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
