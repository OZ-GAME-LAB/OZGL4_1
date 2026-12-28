// 주사위 아이콘에 은은한 빛줄기가 스쳐 지나가는 UI 셰이더.
// 등급(색)과 주사위 안에서의 위치는 DiceShine 컴포넌트가 정점의 uv1에 넣어 준다. 그래서 머티리얼 하나를 모두 같이 쓴다.
// 주사위가 아닌 그림(등급 0)은 원래 그림 그대로 그린다.
// 색과 속도는 머티리얼의 인스펙터에서 바꾼다.
// 작성자: RMS
Shader "DiceHero/UI/Dice Shine"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [Header(Common)]
        _CommonCore ("Core", Color) = (1, 1, 1, 1)
        _CommonEdge ("Edge", Color) = (0.7255, 0.7686, 0.8549, 1)
        [Header(Rare)]
        _RareCore ("Core", Color) = (0.7686, 0.9647, 1, 1)
        _RareEdge ("Edge", Color) = (0.7765, 0.6353, 1, 1)
        [Header(Epic)]
        _EpicCore ("Core", Color) = (1, 0.8784, 0.9725, 1)
        _EpicEdge ("Edge", Color) = (0.7137, 0.4627, 1, 1)
        [Header(Legend)]
        _LegendCore ("Core", Color) = (1, 1, 0.7686, 1)
        _LegendEdge ("Edge", Color) = (1, 0.6588, 0.1176, 1)

        [Header(Motion)]
        _Strength ("Strength", Range(0, 1)) = 0.65
        _Width ("Width", Range(0.05, 1)) = 0.34
        _Period ("Period (sec)", Range(1, 10)) = 3.5
        _Sweep ("Sweep (sec)", Range(0.2, 3)) = 0.9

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
                float4 shine : TEXCOORD1;   // xy = 주사위 안의 위치(0~1), z = 등급(0 = 없음, 1 일반, 2 희귀, 3 전설, 4 영웅), w = 시작 시차
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
                float4 shine : TEXCOORD2;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _ClipRect;
            fixed4 _CommonCore, _CommonEdge, _RareCore, _RareEdge, _LegendCore, _LegendEdge, _EpicCore, _EpicEdge;
            float _Strength, _Width, _Period, _Sweep;

            v2f vert(appdata v)
            {
                v2f o;
                o.local = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                o.shine = v.shine;
                return o;
            }

            // 색은 눈에 보이는 값(감마)으로 섞는다
            float3 ToGamma(float3 c)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                c = LinearToGammaSpace(c);
                #endif
                return c;
            }

            float3 ToWorking(float3 c)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
                #endif
                return c;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                float grade = i.shine.z;

                if (grade > 0.5)
                {
                    // 1) 도트 한 칸(64x64) 단위로 끊어서 그림체에 맞춘다
                    float2 p = (floor(i.shine.xy * 64) + 0.5) / 64;

                    // 2) 비스듬한 빛줄기가 _Sweep초 동안 지나가고, 다음 주기까지 쉰다
                    float t = frac(_Time.y / _Period - i.shine.w) * _Period;
                    float lineAt = -0.35 + 2.2 * saturate(t / _Sweep);
                    float band = saturate(1 - abs(p.x + p.y * 0.5 - lineAt) / _Width);
                    band = ceil(band * 4) / 4;   // 밝기를 4단계로 끊는다

                    // 3) 줄기 가운데는 Core, 가장자리는 Edge
                    float3 core = grade > 3.5 ? _EpicCore.rgb : grade > 2.5 ? _LegendCore.rgb : grade > 1.5 ? _RareCore.rgb : _CommonCore.rgb;
                    float3 edge = grade > 3.5 ? _EpicEdge.rgb : grade > 2.5 ? _LegendEdge.rgb : grade > 1.5 ? _RareEdge.rgb : _CommonEdge.rgb;
                    float3 shine = lerp(ToGamma(edge), ToGamma(core), smoothstep(0.35, 0.9, band));

                    // 4) 점과 외곽선처럼 어두운 곳은 빛나지 않게
                    float3 src = ToGamma(tex.rgb);
                    float bright = smoothstep(0.3, 0.65, dot(src, float3(0.299, 0.587, 0.114)));
                    tex.rgb = ToWorking(lerp(src, shine, band * _Strength * bright));
                }

                fixed4 color = tex * i.color;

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
