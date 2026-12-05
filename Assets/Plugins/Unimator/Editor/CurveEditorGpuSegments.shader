Shader "Hidden/Unimator/CurveEditorGpuSegments"
{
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

            struct SegmentRecord
            {
                float4 start;
                float4 end;
                float4 sample;
                float4 color;
            };

            StructuredBuffer<SegmentRecord> _Segments;
            float4x4 _DrawingToView;
            float4x4 _GuiMatrix;
            float4x4 _LocalToClip;
            float _UseExplicitClip;
            float4 _ClipRect;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 localPosition : TEXCOORD0;
                float4 color : COLOR0;
            };

            float EvaluateSegment(SegmentRecord segmentRecord, float t)
            {
                if (isinf(segmentRecord.start.z) || isinf(segmentRecord.end.z))
                    return t < 1.0 ? segmentRecord.start.y : segmentRecord.end.y;

                float duration = segmentRecord.end.x - segmentRecord.start.x;
                float t2 = t * t;
                float t3 = t2 * t;
                float h00 = 2.0 * t3 - 3.0 * t2 + 1.0;
                float h10 = t3 - 2.0 * t2 + t;
                float h01 = -2.0 * t3 + 3.0 * t2;
                float h11 = t3 - t2;
                return h00 * segmentRecord.start.y +
                       h10 * duration * segmentRecord.start.z +
                       h01 * segmentRecord.end.y +
                       h11 * duration * segmentRecord.end.z;
            }

            float2 ToViewPosition(SegmentRecord segmentRecord, float t)
            {
                float time = lerp(segmentRecord.start.x, segmentRecord.end.x, t);
                float value = EvaluateSegment(segmentRecord, t);
                return mul(_DrawingToView, float4(time, value, 0.0, 1.0)).xy;
            }

            Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
            {
                static const float2 quadCorners[6] =
                {
                    float2(0.0, -1.0),
                    float2(1.0, -1.0),
                    float2(1.0, 1.0),
                    float2(0.0, -1.0),
                    float2(1.0, 1.0),
                    float2(0.0, 1.0)
                };

                SegmentRecord segmentRecord = _Segments[instanceId];
                bool overlay = vertexId >= 6;
                uint localVertexId = overlay ? vertexId - 6 : vertexId;
                float2 corner = quadCorners[localVertexId];
                float2 first = ToViewPosition(segmentRecord, segmentRecord.sample.x);
                float2 second = ToViewPosition(segmentRecord, segmentRecord.sample.y);
                float2 direction = second - first;
                float directionLength = max(length(direction), 0.0001);
                float2 normal = float2(-direction.y, direction.x) / directionLength;
                float thickness = overlay ? 1.0 : 3.0;
                float2 pixelPosition = lerp(first, second, corner.x) + normal * corner.y * thickness * 0.5;

                Varyings output;
                if (_UseExplicitClip > 0.5)
                    output.position = mul(_LocalToClip, float4(pixelPosition, 0.0, 1.0));
                else
                {
                    float4 guiPosition = mul(_GuiMatrix, float4(pixelPosition, 0.0, 1.0));
                    output.position = mul(UNITY_MATRIX_VP, guiPosition);
                }
                output.localPosition = pixelPosition;
                output.color = segmentRecord.color;
                if (!overlay)
                    output.color.a *= 0.5 * segmentRecord.sample.z;
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                clip(input.localPosition.x - _ClipRect.x);
                clip(input.localPosition.y - _ClipRect.y);
                clip(_ClipRect.z - input.localPosition.x);
                clip(_ClipRect.w - input.localPosition.y);
                return input.color;
            }
            ENDCG
        }
    }

    Fallback Off
}
