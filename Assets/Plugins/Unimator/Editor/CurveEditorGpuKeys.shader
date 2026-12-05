Shader "Hidden/Unimator/CurveEditorGpuKeys"
{
    Properties
    {
        _MainTex ("Key Icon", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "UnityCG.cginc"

            struct PointRecord
            {
                float4 rect;
                float4 color;
            };

            StructuredBuffer<PointRecord> _Points;
            sampler2D _MainTex;
            float4x4 _GuiMatrix;
            float4x4 _LocalToClip;
            float _UseExplicitClip;
            float4 _ClipRect;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
                float4 color : COLOR0;
            };

            Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                static const float2 corners[6] =
                {
                    float2(0.0, 0.0),
                    float2(1.0, 0.0),
                    float2(1.0, 1.0),
                    float2(0.0, 0.0),
                    float2(1.0, 1.0),
                    float2(0.0, 1.0)
                };

                PointRecord pointRecord = _Points[instanceId];
                float2 corner = corners[vertexId];
                float2 pixelPosition = lerp(pointRecord.rect.xy, pointRecord.rect.zw, corner);

                Varyings output;
                float4 guiPosition = mul(_GuiMatrix, float4(pixelPosition, 0.0, 1.0));
                output.position = _UseExplicitClip > 0.5
                    ? mul(_LocalToClip, float4(pixelPosition, 0.0, 1.0))
                    : mul(UNITY_MATRIX_VP, guiPosition);
                output.uv = float2(corner.x, 1.0 - corner.y);
                output.localPosition = pixelPosition;
                output.color = pointRecord.color;
                return output;
            }

            fixed3 ResolveDopeSheetRowBackground(fixed3 keyTint)
            {
                const fixed3 timeline = fixed3(0.12, 0.135, 0.13);
                fixed3 overlay;
                fixed opacity;

                if (keyTint.b > keyTint.r * 1.2 && keyTint.b > keyTint.g * 1.1)
                {
                    overlay = fixed3(0.30, 0.80, 1.0);
                    opacity = 0.035;
                }
                else if (keyTint.g > keyTint.r * 1.2 && keyTint.g > keyTint.b * 1.2)
                {
                    overlay = fixed3(0.596, 0.984, 0.596);
                    opacity = 0.035;
                }
                else if (keyTint.r > keyTint.g * 1.2 && keyTint.r > keyTint.b * 1.2)
                {
                    overlay = fixed3(0.859, 0.439, 0.576);
                    opacity = 0.035;
                }
                else
                {
                    overlay = fixed3(1.0, 1.0, 1.0);
                    opacity = 0.02;
                }
                return lerp(timeline, overlay, opacity);
            }

            fixed KeySilhouetteAlpha(float2 uv)
            {
                // DOPESHEET_Key and DOPESHEET_GroupKeyMaster are authored on the
                // same 9x16 pixel silhouette: twelve full-width rows followed by
                // a four-step tail. This mask is the opaque backing under the icon.
                float column = min(8.0, floor(saturate(uv.x) * 9.0));
                float rowFromTop = min(15.0, floor(saturate(1.0 - uv.y) * 16.0));
                float inset = max(0.0, rowFromTop - 11.0);
                return step(inset, column) * step(column, 8.0 - inset);
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                clip(input.localPosition.x - _ClipRect.x);
                clip(input.localPosition.y - _ClipRect.y);
                clip(_ClipRect.z - input.localPosition.x);
                clip(_ClipRect.w - input.localPosition.y);

                fixed4 iconColor = tex2D(_MainTex, input.uv);
#if !defined(UNITY_COLORSPACE_GAMMA)
                // Editor IMGUI presents embedded icon pixels in gamma space.
                // Procedural rendering samples an sRGB texture as linear, which
                // otherwise makes the same icon visibly darker than GUI.DrawTexture.
                iconColor.rgb = LinearToGammaSpace(iconColor.rgb);
#endif
                fixed visualAlpha = abs(input.color.a);
                fixed4 tintedColor = iconColor * fixed4(input.color.rgb, visualAlpha);
                if (input.color.a < 0.0)
                {
                    fixed silhouetteAlpha = KeySilhouetteAlpha(input.uv);
                    fixed iconContribution = iconColor.a * visualAlpha;
                    fixed3 isolatedColor = lerp(
                        ResolveDopeSheetRowBackground(input.color.rgb),
                        iconColor.rgb * input.color.rgb,
                        iconContribution);
                    return fixed4(isolatedColor, silhouetteAlpha);
                }
                return tintedColor;
            }
            ENDCG
        }
    }

    Fallback Off
}
