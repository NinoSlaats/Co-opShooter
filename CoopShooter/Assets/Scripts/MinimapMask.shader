// Tekent de minimap als een rondje dat met de speler meedraait.
// Wordt gebruikt door Minimap.cs; je hoeft hier niets mee te doen.
Shader "Hidden/CoopShooter/MinimapMask"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _UVRect;       // welk stuk van de kaart (x, y, breedte, hoogte)
            float _Rotation;      // draaiing in radialen
            float4 _Background;   // kleur buiten de kaart
            float4 _EdgeColor;    // kleur van de rand
            float _Edge;          // dikte van de rand (0 - 0.5)

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = i.uv - 0.5;
                float d = length(p);

                // Buiten de cirkel: doorzichtig (zachte rand)
                float alpha = 1.0 - smoothstep(0.495, 0.5, d);
                if (alpha <= 0.0) discard;

                // Draaien
                float s = sin(_Rotation);
                float c = cos(_Rotation);
                float2 r = float2(p.x * c - p.y * s, p.x * s + p.y * c);
                float2 uv = _UVRect.xy + (r + 0.5) * _UVRect.zw;

                fixed4 col = tex2D(_MainTex, uv);
                if (uv.x < 0.0 || uv.y < 0.0 || uv.x > 1.0 || uv.y > 1.0) col = _Background;

                // Rand
                float edge = smoothstep(0.5 - _Edge, 0.5 - _Edge * 0.6, d);
                col = lerp(col, _EdgeColor, edge);
                col.a = alpha;
                return col;
            }
            ENDCG
        }
    }
}
