// The Mac spark shader (Powers.swift), in HLSL.
struct Spark { float4 ab; float4 color; float4 shape; };
cbuffer V : register(b0) { float4 view; };
StructuredBuffer<Spark> sparks : register(t0);

struct V2F
{
    float4 pos : SV_Position;
    float2 p : TEXCOORD0;
    nointerpolation float4 color : COLOR0;
    nointerpolation float4 ab : COLOR1;
    nointerpolation float4 shape : COLOR2;
};

V2F vs(uint v : SV_VertexID, uint i : SV_InstanceID)
{
    Spark q = sparks[i];
    float2 a = q.ab.xy, b = q.ab.zw, d = b - a; float l = length(d); d = l > .001 ? d / l : float2(1, 0);
    float r = max(q.shape.x, q.shape.y), pad = q.shape.z == 0 ? r * 4 + 3 : r * 1.5 + 2;
    float2 c = float2(v & 1 ? 1 : -1, v & 2 ? 1 : -1);
    float2 p = (c.x > 0 ? b : a) + d * c.x * pad + float2(-d.y, d.x) * c.y * pad;
    V2F o;
    o.pos = float4((p - view.xy) / view.zw * 2 - 1, 0, 1);
    o.p = p; o.color = q.color; o.ab = q.ab; o.shape = q.shape;
    return o;
}

float4 ps(V2F input) : SV_Target
{
    float2 a = input.ab.xy, b = input.ab.zw, p = input.p;
    float aa = length(fwidth(p)) * .7, r = input.shape.x, A = input.color.a; float3 col = input.color.rgb; int kind = int(input.shape.z);
    if (kind == 0) {                                            // lightning: white core, coloured edge, soft glow
        float2 ba = b - a; float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0), w = lerp(input.shape.x, input.shape.y, t), d = length(p - a - ba * t);
        float edge = clamp(.5 - (d - w * 1.25 - .5) / aa, 0.0, 1.0), glow = .34 * exp(-d * d / (w * w * 5 + 2)) * step(.05, w);
        float al = max(edge, glow) * A; return float4(col * al, al);
    }
    if (kind == 7) {
        float2 ba = b - a; float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float al = clamp(.5 - (length(p - a - ba * t) - lerp(input.shape.x, input.shape.y, t) * .55) / aa, 0.0, 1.0) * A;
        return float4(al, al, al, al);
    }
    float2 q = (p - a) / max(r, .01); float e = aa / max(r, .01), cs = cos(input.shape.w), sn = sin(input.shape.w);
    float2 g = float2(q.x * cs + q.y * sn, -q.x * sn + q.y * cs);
    if (kind == 1) {                                            // flame: a drop with a hot middle
        float d = length(float2(q.x * (1 + max(0.0, q.y) * .55), q.y * (q.y > 0 ? .78 : 1.0)));
        float al = (1 - smoothstep(.72, 1.0, d)) * A;
        float3 hot = lerp(col, float3(1, .96, .72), 1 - smoothstep(.1, .62, length(q + float2(0, .22))));
        return float4(hot * al, al);
    }
    if (kind == 2) {                                            // snowflake: six arms with a dark enough edge for white pages
        float an = atan2(g.y, g.x), s6 = 3.14159 / 3; an = abs(frac(an / s6 + .5) - .5) * s6; float2 h = length(g) * float2(cos(an), sin(an));
        float d = max(h.y - .09, h.x - 1); float2 n = h - float2(.52, 0); d = min(d, max(abs(n.y - n.x) - .09, max(n.x - .26, -n.x)));
        float in1 = clamp(.5 - d / e, 0.0, 1.0), rim = clamp(.5 - (d - .13) / e, 0.0, 1.0) * .85;
        float al = max(in1, rim) * A; return float4(lerp(col, float3(1, 1, 1), in1) * al, al);
    }
    if (kind == 3) {                                            // four-pointed star
        float2 h = abs(g); float d = (sqrt(h.x) + sqrt(h.y)) - 1;
        float al = clamp(.5 - d / (e * 1.5 + .02), 0.0, 1.0), glow = .25 * exp(-dot(g, g) * 5);
        float k = max(al, glow) * A; return float4(lerp(col, float3(1, 1, 1), 1 - smoothstep(-.75, -.35, d)) * k, k);
    }
    if (kind == 4) {                                            // ring on the ground
        float2 h = float2(q.x, q.y / .5); float d = abs(length(h) - .86) - .09;
        float al = clamp(.5 - d / (e * 1.6), 0.0, 1.0) * A * .9; return float4(col * al, al);
    }
    if (kind == 5) {                                            // smoke
        float d = min(length(g - float2(.25, .1)) / .72, min(length(g + float2(.32, -.08)) / .62, length(g + float2(0, .28)) / .66));
        float al = (1 - smoothstep(.55, 1.0, d)) * A; return float4(col * al, al);
    }
    float d = max(max(abs(g.x), abs(g.y)), (abs(g.x) + abs(g.y)) * .72) - .8;  float inn = clamp(.5 - (d + .16) / e, 0.0, 1.0), all = clamp(.5 - d / e, 0.0, 1.0) * A;   // stone
    return float4(lerp(float3(.98, .97, .95), col * (q.y > 0 ? 1.12 : .85), inn) * all, all);
}
