Shader "Game/UI/ItemEdge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ArtSaturation ("Art Saturation", Range(0,2)) = 1
        _ArtContrast ("Art Contrast", Range(0.5,1.5)) = 1
        _ArtExposure ("Art Exposure", Range(0.5,1.5)) = 1
        [Toggle] _UseItemEdge ("Use Item Edge Mesh", Float) = 1
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float4 uv : TEXCOORD0;
                float4 bounds : TEXCOORD1;
                float4 edge : TEXCOORD2;
                float4 settings : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 bounds : TEXCOORD1;
                fixed4 edge : TEXCOORD2;
                float4 settings : TEXCOORD3;
                float4 world : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            fixed4 _Color, _TextureSampleAdd;
            float4 _ClipRect;
            float _ArtSaturation, _ArtContrast, _ArtExposure, _UseItemEdge;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv.xy; o.bounds = v.bounds;
                o.edge = v.edge; o.settings = v.settings;
                o.color = v.color * _Color;
                return o;
            }
            fixed4 sampleSprite(float2 uv, float4 bounds)
            {
                float valid = step(bounds.x, uv.x) * step(bounds.y, uv.y) * step(uv.x, bounds.z) * step(uv.y, bounds.w);
                return (tex2D(_MainTex, clamp(uv, bounds.xy, bounds.zw)) + _TextureSampleAdd) * valid;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                // Plain backdrop quads have no item-edge vertex channels.
                if (_UseItemEdge < .5) { i.bounds = float4(0,0,1,1); i.settings = 0; i.edge = 0; }
                fixed4 main = sampleSprite(i.uv, i.bounds);
                // Grade painted art in perceptual sRGB, consistently in Linear and Gamma projects.
                if (_ArtSaturation != 1 || _ArtContrast != 1 || _ArtExposure != 1)
                {
                    float3 art = main.rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                    art = LinearToGammaSpace(art);
                    #endif
                    float gray = dot(art, float3(.299,.587,.114));
                    art = lerp(gray.xxx, art, _ArtSaturation);
                    art = saturate(((art - .5) * _ArtContrast + .5) * _ArtExposure);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    art = GammaToLinearSpace(art);
                    #endif
                    main.rgb = art;
                }
                float2 d = i.settings.xy;
                fixed a = main.a;
                a = max(a, sampleSprite(i.uv + float2(d.x,0), i.bounds).a);
                a = max(a, sampleSprite(i.uv - float2(d.x,0), i.bounds).a);
                a = max(a, sampleSprite(i.uv + float2(0,d.y), i.bounds).a);
                a = max(a, sampleSprite(i.uv - float2(0,d.y), i.bounds).a);
                a = max(a, sampleSprite(i.uv + d * .7071, i.bounds).a);
                a = max(a, sampleSprite(i.uv - d * .7071, i.bounds).a);
                a = max(a, sampleSprite(i.uv + float2(d.x,-d.y) * .7071, i.bounds).a);
                a = max(a, sampleSprite(i.uv + float2(-d.x,d.y) * .7071, i.bounds).a);
                float pulse = lerp(1, .86 + .14 * sin(_Time.y * 14), i.settings.w);
                float edgeAlpha = a * (1-main.a) * i.edge.a * pulse;
                float alpha = main.a + edgeAlpha;
                float luminance = dot(main.rgb, float3(.299,.587,.114));
                main.rgb = lerp(main.rgb, luminance.xxx, i.settings.z);
                fixed4 col = fixed4((main.rgb * main.a + i.edge.rgb * edgeAlpha) / max(alpha,.0001), alpha) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(i.world.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - .001);
                #endif
                return col;
            }
            ENDCG
        }
    }
}
