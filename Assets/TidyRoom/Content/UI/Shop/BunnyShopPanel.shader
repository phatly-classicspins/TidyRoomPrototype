Shader "UI/BunnyShopStarterPanel" {
 Properties {
 [PerRendererData] _MainTex ("Sprite Texture",2D)="white" {}
 _Color("Tint",Color)=(1,1,1,1)
 _PanelMode("Reward Panel",Float)=0
 _PanelColor("Panel Color",Color)=(1,1,1,1)
 _StencilComp("Stencil Comparison",Float)=8
 _Stencil("Stencil ID",Float)=0
 _StencilOp("Stencil Operation",Float)=0
 _StencilWriteMask("Stencil Write Mask",Float)=255
 _StencilReadMask("Stencil Read Mask",Float)=255
 _ColorMask("Color Mask",Float)=15
 [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip",Float)=0
 }
 SubShader {
 Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True"}
 Stencil {Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask]}
 Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha ColorMask [_ColorMask]
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
 #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
 #include "UnityCG.cginc"
 #include "UnityUI.cginc"
 struct appdata {float4 vertex:POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;};
 struct v2f {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float4 world:TEXCOORD1;};
 sampler2D _MainTex;fixed4 _Color,_TextureSampleAdd,_PanelColor;float _PanelMode;float4 _ClipRect;
 v2f vert(appdata v){v2f o;o.world=v.vertex;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color*_Color;return o;}
 float rr(float2 p,float2 c,float2 h,float r){float2 q=abs(p-c)-h+r;return length(max(q,0))+min(max(q.x,q.y),0)-r;}
 fixed4 frag(v2f i):SV_Target {
 fixed4 c=tex2D(_MainTex,i.uv)+_TextureSampleAdd;
 if(_PanelMode>.5){float fill=saturate((1-min(c.r,min(c.g,c.b)))*7);c.rgb=lerp(float3(1,1,1),_PanelColor.rgb,fill);}
 bool inner=_PanelMode<.5&&i.uv.x>.035&&i.uv.x<.965;
 if(inner&&rr(float2(i.uv.x*680,(1-i.uv.y)*361),float2(340,117),float2(320,99),26)<0){float light=dot(c.rgb,float3(.3,.5,.2));c.rgb=lerp(float3(.76,.45,.98),float3(.97,.86,1),saturate((light-.55)*2.2));}
 if(inner&&rr(float2(i.uv.x*680,(1-i.uv.y)*361),float2(340,272),float2(320,54),24)<0){float light=dot(c.rgb,float3(.3,.5,.2));c.rgb=lerp(float3(.34,.055,.64),float3(.58,.17,.92),saturate(light));}
 c*=i.color;
 #ifdef UNITY_UI_CLIP_RECT
 c.a*=UnityGet2DClipping(i.world.xy,_ClipRect);
 #endif
 #ifdef UNITY_UI_ALPHACLIP
 clip(c.a-.001);
 #endif
 return c;
 }
 ENDCG
 }
 }
}
