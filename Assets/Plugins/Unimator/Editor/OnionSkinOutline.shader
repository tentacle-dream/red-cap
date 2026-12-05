Shader "Hidden/Unimator/OnionSkinOutline"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _CurrentPoseMask ("Current Pose Mask", 2D) = "black" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _OutlineTexelRadius ("Outline Texel Radius", Float) = 1
        _DisplayMode ("Display Mode", Float) = 0
        _UseCurrentPoseMask ("Use Current Pose Mask", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _CurrentPoseMask;
            float4 _OnionTexelSize;
            fixed4 _Color;
            float _OutlineTexelRadius;
            float _DisplayMode;
            float _UseCurrentPoseMask;

            fixed4 frag(v2f_img input) : SV_Target
            {
                fixed4 source = tex2D(_MainTex, input.uv);
                float alpha = source.a;
                float3 rgb = source.rgb * _Color.rgb;
                if (_DisplayMode >= 0.5)
                {
                    float alphaThreshold = 0.01;
                    float2 offset = _OnionTexelSize.xy * _OutlineTexelRadius;
                    float neighbor = 0.0;
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2( offset.x, 0.0)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2(-offset.x, 0.0)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2(0.0,  offset.y)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2(0.0, -offset.y)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2( offset.x,  offset.y)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2(-offset.x,  offset.y)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2( offset.x, -offset.y)).a);
                    neighbor = max(neighbor, tex2D(_MainTex, input.uv + float2(-offset.x, -offset.y)).a);

                    alpha = step(alphaThreshold, neighbor) * (1.0 - step(alphaThreshold, source.a));
                    rgb = _Color.rgb;
                }
                if (_UseCurrentPoseMask > 0.5)
                    alpha *= saturate(1.0 - tex2D(_CurrentPoseMask, input.uv).a);
                return fixed4(rgb, _Color.a * alpha);
            }
            ENDCG
        }
    }
}
