import AppKit
import Metal
import QuartzCore
import simd

private let shaderSource = """
#include <metal_stdlib>
using namespace metal;
struct Prim { float4 a, b, low, up, info; };
struct U { float4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, line, inner, acc, p1, p2, p3, eyes, spot, skull; };
// The picture is drawn in squares. Each has its share of the list: where it starts, where the bones end that are near it, where those end whose shadow falls on it, and where the thin lines end that cross it.
struct Tile { float4 box; uint4 share; };
struct V { float4 pos [[position]]; uint4 share [[flat]]; };
vertex V vs(uint i [[vertex_id]], uint n [[instance_id]], constant Tile *tiles [[buffer(0)]]) {
    float4 b = tiles[n].box; V o; o.pos = float4(i & 2 ? b.z : b.x, i & 1 ? b.w : b.y, 0, 1); o.share = tiles[n].share; return o;
}

static float cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }
// Exact distance to a capsule whose ends have different radii, how far along it the nearest point is, and the same as if it were leaning towards its thin end.
static float3 cone(float2 p, float2 a, float2 b, float ra, float rb) {
    float2 ba = b - a, q = p - a; float l2 = dot(ba, ba), dr = ra - rb;
    if (l2 <= dr * dr + 1e-4) { float x = length(q) - ra, y = length(p - b) - rb; return x < y ? float3(x, 0, 0) : float3(y, 1, 1); }
    float l = sqrt(l2), s = dr / l, c = sqrt(1 - s * s); float2 w = float2(abs(cross2(ba, q)), dot(ba, q)) / l; float k = w.y * c - w.x * s, lean = w.x * s / c;
    return float3(k < 0 ? length(w) - ra : k > c * l ? length(w - float2(0, l)) - rb : w.x * c + w.y * s - ra, clamp((w.y - lean) / l, 0.0, 1.0), clamp((w.y + lean) / l, 0.0, 1.0));
}
// The same for one place along a bone that is pressed flat: as wide as before but not as high.
static float flattened(float2 p, constant Prim &q, float t) {
    float r = mix(q.a.w, q.b.w, t); float2 k = float2(1, r / mix(q.a.w / q.low.z, q.b.w / q.low.w, t)), off = (p - mix(q.a.xy, q.b.xy, t)) * k; return (length(off) - r) * length(off) / max(length(off * k), 1e-3);
}
struct Hit { float d, z, r, t; float2 off, away; };  // how far the edge of a bone is; its depth, its thickness and the place along it where it is nearest, and the way there; and the way straight out of it
static Hit hit(float2 p, constant Prim &q) {
    // How flat a bone is changes from one end to the other, more so near its thin end, so look for the place along it first.
    float flat = (q.low.z + q.low.w) / 2; float2 k = float2(1, flat); Hit h;
    if (q.info.x > 2 && q.info.x < 8 && abs(q.low.z - q.low.w) > .02) {        // the legs of a cat that lies down are pressed much more at one end: go to where the edge is nearest. Far away that makes no difference
        float3 c = cone(p, q.a.xy, q.b.xy, q.a.w, q.b.w); h.d = c.x; h.t = c.y; k.y = 1;
        if (h.d < 12) {
            float t = .5, w = .5; float3 e = float3(flattened(p, q, 0), flattened(p, q, .5), flattened(p, q, 1));
            for (int i = 0; i < 4; i++) {
                if (min(e.x, e.z) < e.y) { if (e.x < e.z) { t -= w; e.y = e.x; } else { t += w; e.y = e.z; } }
                w /= 2; e.x = flattened(p, q, max(t - w, 0.0)); e.z = flattened(p, q, min(t + w, 1.0));
            }
            h.t = clamp(t + w * clamp((e.x - e.z) / max(e.x + e.z - 2 * e.y, 1e-4) / 2, -1.5, 1.5), 0.0, 1.0); h.d = flattened(p, q, h.t); k.y = mix(q.a.w, q.b.w, h.t) / mix(q.a.w / q.low.z, q.b.w / q.low.w, h.t);
        }
    } else {
        float3 c = cone(p * k, q.a.xy * k, q.b.xy * k, q.a.w, q.b.w);
        if (q.low.z != q.low.w) { flat = mix(q.low.z, q.low.w, c.z); k.y = flat; c = cone(p * k, q.a.xy * k, q.b.xy * k, q.a.w, q.b.w); }
        h.d = c.x; h.t = c.y; if (flat != 1) { float2 off = (p - mix(q.a.xy, q.b.xy, h.t)) * k; h.d *= length(off) / max(length(off * k), 1e-3); }
    }
    h.z = mix(q.a.z, q.b.z, h.t); h.r = mix(q.a.w, q.b.w, h.t); h.off = (p - mix(q.a.xy, q.b.xy, h.t)) * k; h.away = h.off * k / max(length(h.off * k), 1e-3);
    return h;
}
static float smin(float a, float b, float k) { if (k < .01) return min(a, b); float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * .25; }
// Two outlines grow together, the more so the larger k is. How far each one is, and the way straight out of it.
static float3 meld(float3 a, float3 b, float k) { float h = k < .01 ? 0.0 : max(k - abs(a.x - b.x), 0.0) / k; return float3(smin(a.x, b.x, k), mix(a.yz, b.yz, b.x < a.x ? 1 - h / 2 : h / 2)); }
// How much the ways out of two outlines differ: 0 where one goes on in the other, 2 where they face each other.
static float kink(float3 a, float3 b) { return length(a.yz / max(length(a.yz), 1e-3) - b.yz / max(length(b.yz), 1e-3)); }
// Distance in the picture to an eyelid: a line from the inner corner of the eye to the outer one, bent in the middle and more so on one side.
static float lid(float2 o, float2 across, float2 above, float wide, float high, float bend, float lean) {
    float d = 1e3; float2 u = high * above - wide * across;
    for (int i = 1; i < 13; i++) { float g = i * .261799; float2 v = -wide * cos(g) * across + (high + bend * sin(g) + lean * sin(2 * g)) * above, b = v - u, q = o - u; d = min(d, length(q - b * clamp(dot(q, b) / dot(b, b), 0.0, 1.0))); u = v; }
    return d;
}
static float cover(float d, float aa) { return clamp(.5 - d / aa, 0.0, 1.0); }
static float hash(float2 p) { return fract(sin(dot(p, float2(41.3, 289.1))) * 43758.5); }

static float4 shade(float2 at, constant U &u, constant Prim *pr, constant float4 *about, constant ushort *list, constant float4 *edge, int4 share) {
    float s = u.view.x, aa = 1.3 / s;
    float2 p = float2(at.x, u.view.y - at.y) / s;
    float best = -1e4, nearest = 1e3; int win = 0, next = 0, before = -2; bool cat = u.spot.z > 0; float wt = 0, nt = 0; float3 nrm = float3(0, 0, 1);
    // Every limb: how far its smooth outline is and the way straight out of it (skin), how far its nearest bone is, and how far its foot is.
    float3 skin[11], web = float3(1e3, 0, 0), last = web; float bone[11], foot[11]; for (int i = 0; i < 11; i++) { skin[i] = float3(1e3, 0, 0); bone[i] = 1e3; foot[i] = 1e3; }
    for (int j = share.x; j < share.y; j++) {
        int i = list[j]; float3 around = about[i].xyz; float2 to = p - around.xy; if (dot(to, to) > around.z * around.z) continue;      // too far away to matter
        constant Prim &q = pr[i]; Hit h = hit(p, q); int part = int(q.info.x), g = int(q.info.w); float3 now = float3(h.d, h.away);
        if (g == 11) { if (q.up.w >= 0) web = meld(web, now, 2 * kink(web, now)); continue; }      // what fills a gap only counts for the outline, and the throat only for the thin lines
        float k = q.up.w;
        if (part > 2 && part < 8) { float b = kink(skin[g], now); k *= min(1.0, b * b / 2); }      // the bones of a leg melt into each other where they meet at an angle, not where one goes on in the other
        skin[g] = k < 0 ? meld(skin[g], before == i - 1 ? meld(last, now, -k) : now, 0) : meld(skin[g], now, k); last = now; before = i;
        bone[g] = min(bone[g], h.d); if (h.d < nearest) { nearest = h.d; next = i; nt = h.t; }
        if (part == 7) foot[g] = min(foot[g], h.d);
        if (h.d < 0) {
            float high = sqrt(max(h.r * h.r - dot(h.off, h.off), 0.0)), z = h.z + high - (g == 9 ? 200 : part == 1 ? 5 : 0);      // the neck stays under the fur of the head
            if (z > best) { best = z; win = i; wt = h.t; nrm = float3(h.off, high) / h.r; }
        }
    }
    float3 whole = meld(skin[0], skin[9], 0); for (int g = 1; g < 9; g++) whole = meld(whole, skin[g], g == 1 ? 5.18 : g < 4 ? 2.5 : g < 6 ? 4.66 : g < 8 ? 3.91 : 5.65);      // body, head, ears, legs and tail grow together
    float D = min(meld(whole, web, 2 * kink(whole, web)).x, skin[10].x), ow = u.p1.y, inside = cover(D, aa), rim = cover(D - ow, aa);
    float4 c = 0;
    if (rim < 1) {
        // The shadow lies on the ground, so it is as squashed as the ground is. What is higher up throws a softer one, further to the right.
        float S = 1e3;
        for (int j = share.y; j < share.z; j++) {
            constant Prim &q = pr[list[j]]; float2 tall = max(q.low.xy, float2(0, 0)), soft = 3.2 + .129 * tall, gy = float2(1, 2.669), sa = (q.a.xy + float2(.9 * soft.x, -.9272 * tall.x)) * gy, sb = (q.b.xy + float2(.9 * soft.y, -.9272 * tall.y)) * gy;
            if (length(p * gy - (sa + sb) * .5) < length(sa - sb) * .5 + max(q.a.w, q.b.w) + max(soft.x, soft.y)) { float2 cast = cone(p * gy, sa, sb, q.a.w, q.b.w).xy; S = min(S, cast.x / mix(soft.x, soft.y, cast.y)); }
        }
        float halo = .10 * smoothstep(.15, .45, dot(u.fur.rgb, float3(.33))) * smoothstep(ow + 3.5, ow, D);      // keeps a light coat readable on white pages
        c.a = max(u.p3.x * clamp(.5 - S / 2, 0.0, 1.0), halo);
    }
    c = c * (1 - rim) + float4(u.outline.rgb, 1) * rim;
    if (inside <= 0) return c;
    if (best < -9e3) { win = next; wt = nt; best = mix(pr[next].a.z, pr[next].b.z, nt); }
    constant Prim &w = pr[win];
    int part = int(w.info.x), own = int(w.info.w), pat = int(u.p1.x);
    float T = mix(w.info.y, w.info.z, wt), brim = bone[own], dorsal = dot(nrm, w.up.xyz), sock = foot[own];       // a sock goes up to a few units above the foot
    if (part == 0) T = cone(p, pr[0].a.xy, pr[5].b.xy, pr[0].a.w, pr[5].b.w).y;      // the markings run along the whole body, not along each of its six bones
    if (part == 8 && cat) {                                                    // the ear of a cat is ten pairs of bones: its markings go by the line up its middle, and its brim lies around both strands
        int root = win - 2 * int(w.info.y * 10 + .5) - (w.up.w < 0 ? 1 : 0); brim = 1e3;
        float2 low = (pr[root].a.xy + pr[root + 1].a.xy) * .5, up = (pr[root + 18].b.xy + pr[root + 19].b.xy) * .5 - low; T = dot(p - low, up) / max(dot(up, up), 1.0);
        for (int i = root; i < root + 20; i += 2) {
            constant Prim &q = pr[i]; constant Prim &o = pr[i + 1];
            brim = min(brim, cone(p, (q.a.xy + o.a.xy) * .5, (q.b.xy + o.b.xy) * .5, q.a.w + length(q.a.xy - o.a.xy) * .5, q.b.w + length(q.b.xy - o.b.xy) * .5).x);
        }
    }
    float3 vF = u.headF.xyz, vL = u.headL.xyz, vU = u.headU.xyz;
    float2 hq = (p - u.headC.xy) / u.headC.w; float hh = 1 - dot(hq, hq);
    if (cat && hh < .001) { hq /= length(hq) * 1.0005; hh = .001; }          // a cat's head is no ball, so the markings go on past the edge of this one
    float3 hv = float3(hq, sqrt(max(hh, 0.0)));
    float f = dot(hv, vF), l = dot(hv, vL), uu = dot(hv, vU);
    bool isHead = part == 2 || part == 12;

    float3 col = u.fur.rgb; float m = 0;
    if (part <= 9 || part == 12) {
        if (pat == 1) {
            float wv = .04 * sin(dorsal * 5);
            if (part == 0 || part == 1) { float b = abs(fract((T + (part == 1 ? .1 : 0.0) + wv) * 3.4) - .5) * 2; m = smoothstep(0.0, .12, b - mix(1.02, .60, clamp(dorsal * .75 + .55, 0.0, 1.0))); }
            else if (part == 9) { float b = abs(fract(T * 5.5) - .5) * 2; m = smoothstep(.0, .15, b - .5); }
            else if (part >= 3 && part <= 6) { float b = abs(fract(T * 4 + .2) - .5) * 2; m = smoothstep(.0, .15, b - .72) * step(.4, T); }
            else if (part == 2 && hh > 0) {
                float a = max(0.0, 1 - smoothstep(.35, .95, uu));
                for (int k = -1; k <= 1; k++) { float len = k == 0 ? .30 : .42; m = max(m, (1 - smoothstep(.03, .065, abs(l - k * .2))) * smoothstep(len, len + .08, uu)); }
                if (abs(l) > .72) m = max(m, 1 - smoothstep(.03, .06, min(abs(uu - .02), abs(uu + .24))));
                (void)a;
            }
        } else if (pat == 2) {
            if (part < 2) m = smoothstep(.12, .2, -dorsal - mix(.45, .1, part == 1 ? 1.0 : smoothstep(.7, 1.0, T)));      // a white chest, and further back only what is right below
            m = max(m, cover(sock - (u.p3.z == 1 ? 5.0 : 3.0), aa));
            if (part == 9) m = smoothstep(.74, .76, T);
            if (part == 2 && hh > 0 && f > 0) m = max(smoothstep(.0, .06, .50 - length(float2(l * .95, uu + .52))), smoothstep(0.0, .03, .10 - abs(l) - max(0.0, uu) * .12) * step(uu, .7) * step(-.5, uu) * (u.p3.z == 1 ? 0.0 : 1.0));
            if (part == 12) m = step(dorsal, .25);
        } else if (pat == 3) {
            if (part < 2) m = step(.42, sin((part == 1 ? 1.0 : T) * 6.5 + 1.2) * .7 + dorsal * .75);
            if (part == 2 && hh > 0) m = step(.0, l * 1.1 + uu * .55 - .28 + .06 * sin(uu * 9));
            if (part == 8) m = w.info.w == 2 ? 1 : 0;
            if (part == 9) m = step(.35, T);
            if (part == 5) m = step(T, .3);
            if (u.p3.z == 4 && part == 8) m = 1;
        } else if (pat == 4) {
            if (part == 9) m = 1;
            if (part == 8) m = cat ? smoothstep(.24, .27, T) : 1.0;        // the root of a cat's ear belongs to the head
            if (part > 2 && part < 8) m = 1 - smoothstep(.0, 7.0, sock);
            if (part == 2 && hh > 0) m = 1 - smoothstep(.45, .95, length(float2(l, uu + .22)) + (f < 0 ? 1.0 : 0.0));
            if (part == 12) m = 1;
        } else if (pat == 5) {
            float2 g = part == 2 ? float2(l, uu) * 2.6 + 7 : float2(T * 4 + part * 3.1, dorsal * 2.1 + 9);
            float2 c = floor(g), o = fract(g) - .5; float r = hash(c);
            m = r > .3 ? 1 - smoothstep(.2, .28, length(o - (r - .5) * .3)) : 0;
            if (part == 2 && f > .3 && uu < .25) m = 0;
            if (part == 7) m = 0;
        } else if (pat >= 6) {                                                 // hero suit
            if (part <= 1 || (part >= 3 && part <= 7)) m = 1;
            if (part == 2 && hh > 0 && f > 0) {
                float se = aa / u.headC.w;
                if (pat == 6) m = cover(max(abs(uu - .03) - .27 + .10 * abs(l) - .05 * smoothstep(.12, .0, abs(l)), abs(l) - .93), se * 1.5);   // eye mask
                else m = 1 - cover(length(float2(l * .92, uu + .62)) - .46, se * 1.5);                       // hood, open around the mouth
            } else if (part == 2 && pat == 7) m = 1;
            if (part == 2 && pat == 6 && hh > 0 && f <= 0) m = 1 - smoothstep(.08, .12, abs(uu - .03));       // the mask's band goes round
            if (part == 8 && pat == 7) m = 1;
        }
        col = mix(col, u.fur2.rgb, clamp(m, 0.0, 1.0));
        if (pat >= 6) {                                                        // boots and belt in the cape's colour
            col = mix(col, u.acc.rgb, part == 0 ? 1 - smoothstep(.055, .075, abs(T - .30)) : cover(sock - 3, aa));
        }
        if (u.p3.z == 1 && pat < 6) col = mix(col, u.inner.rgb, cover(sock - .5, aa));       // fox socks
        if (u.p3.z == 3 && part == 12) col = u.fur2.rgb;                       // bear muzzle
        if (part == 8 && u.p3.z != 4) {                                        // inside of the ear
            float low = u.p3.z == 3 ? 1.0 : smoothstep(.12, .5, T);
            col = mix(col, u.inner.rgb, cover(brim + 2.9, aa * 2) * smoothstep(.15, .4, vF.z) * low);
        }
    } else if (part == 10) col = u.acc.rgb * mix(.86, 1.0, clamp(nrm.y + .7, 0.0, 1.0));
    else if (part == 11) col = float3(.985, .98, .96) * mix(.9, 1.0, clamp(nrm.y + .8, 0.0, 1.0));
    if (part == 11 && u.p2.z < 5 && u.p3.w == 1) col = float3(.95, .75, .25) * mix(.8, 1.05, clamp(nrm.y + .7, 0.0, 1.0));

    // Gently darker towards the ground, which gives light coats some volume
    col *= mix(float3(.945, .925, .90), float3(1), smoothstep(-3.0, -.6, (p.y - u.headC.y) / u.headC.w));

    // The thin lines along the edges of whatever stands in front of something else.
    if (part < 10 || part == 12) {
        float ink = 0;
        for (int j = share.z; j < share.w; j++) {
            float3 a = edge[list[j]].xyz, b = edge[list[j] + 1].xyz; float2 way = b.xy - a.xy, o = p - a.xy; float t = clamp(dot(o, way) / max(dot(way, way), 1e-4), 0.0, 1.0), far = length(o - way * t), wide = mix(a.z, b.z, t); ink = max(ink, cover(far - wide, aa) - cover(far + wide, aa));
        }
        col = mix(col, u.line.rgb, ink);
    }

    // Eyes: two flat rings on the face, each looking a little to its side and up. The line of one that turns away gets thinner, loses the part beyond the edge of the head, and then it fades.
    if (isHead) for (int k = 0; k < 2; k++) {
        float side = k == 0 ? 1 : -1; float3 front = vF * cos(u.headF.w) - vU * sin(u.headF.w), top = vF * sin(u.headF.w) + vU * cos(u.headF.w);
        float3 across = side * vL * cos(u.spot.x) - front * sin(u.spot.x), ahead = side * vL * sin(u.spot.x) + front * cos(u.spot.x), above = top * cos(u.spot.y) - ahead * sin(u.spot.y);
        float facing = ahead.z * cos(u.spot.y) + top.z * sin(u.spot.y), seen = clamp((facing - .1) / .133, 0.0, 1.0); if (seen <= 0) continue;
        float2 o = (p - u.eyes.xy - side * u.eyes.w * vL.xy) / u.eyes.z; if (dot(o, o) > 1.4) continue;
        float2 gx = float2(above.y, -above.x) * side / facing, gy = float2(-across.y, across.x) * side / facing, e = float2(dot(o, gx), dot(o, gy));      // on the ring: out to the side, up
        float2 deep = float2(across.z, above.z); float low = 2 * u.eyes.w / u.eyes.z * facing, past = -(low + dot(e, deep)) / max(length(deep.x * gx + deep.y * gy), 1e-4);      // past the edge of the head
        int mode = int(u.p1.z); float open = mode == 2 ? 0 : u.p1.w, ring = (1 - u.p3.y) / 2, wide = 1 - ring, r = max(length(e), 1e-3), steep = length(e.x * gx + e.y * gy) / r, slim = min(1.0, .47 + .59 * facing) * (.7 + .3 * clamp((facing - .2) / .07, 0.0, 1.0)), px = aa / u.eyes.z;
        float3 ec = dot(abs(u.eye.rgb - u.fur.rgb), float3(1)) > .5 && u.p3.y < .8 ? u.eye.rgb : u.pupil.rgb;      // a shut eye is a line in the colour that shows best
        if (dot(abs(ec - u.fur.rgb), float3(1)) < .3) ec = u.eye.rgb;
        if (mode == 3) {                                                       // dizzy: a line that winds out of the middle, a little more than twice round
            float to = u.view.w * .855 + (side > 0 ? .14 : .35), d = r; float2 end = .92 * float2(cos(to * 6.28318) * side, sin(to * 6.28318)) - e;
            for (float t = 1.3 + fract(side * (atan2(e.y, e.x * side) / 6.28318 - to)); t > .15; t -= 1) d = min(d, abs(r - .4 * t));
            col = mix(col, u.eye.rgb, cover(min(d / steep, length(end.x * across.xy + end.y * above.xy)) - .136 * slim, px) * cover(past, px) * seen);
        } else if (mode == 1) col = mix(col, ec, cover(lid(o, across.xy, above.xy, 1.04 * wide, -.32, .612 * wide, 0) - .168 * slim, px) * cover(past, px) * seen);
        else {
            // The lids are two lines from corner to corner. They lie on each other when the eye is shut.
            float d = (r - wide) / steep, thick = mix(max(ring, .148), ring, open) * slim, stroke = d;
            if (open < .98) {
                float corner = wide * (1.041 - .035 * clamp(2 * open - 1, 0.0, 1.0)), high = .2 * wide * min(1.0, (1 - open) / .45), up = wide * (1.318 * open - .306) - high, under = -wide * (.306 + .424 * open + .235 * clamp((open - .5) / .3, 0.0, 1.0)) - high;
                float lean = .08 * wide * clamp((open - .4) / .3, 0.0, 1.0) * min(1.0, (1 - open) / .15), s = sqrt(max(1 - e.x * e.x / (corner * corner), 0.0));
                d = min(lid(o, across.xy, above.xy, corner, high, up, lean), lid(o, across.xy, above.xy, corner, high, under, 0)); if (e.y < high + up * s - 2 * lean * s * e.x / corner && e.y > high + under * s) d = -d;
                stroke = max(d, past + thick);
            } else if (low * r + wide * dot(e, deep) < 0) {                      // the ring stops at the edge of the head, with two round ends
                float far = length(deep), c = low / wide / far; float2 mid = -c / far * deep, off = sqrt(1 - c * c) / far * float2(-deep.y, deep.x), a = wide * (mid + off) - e, b = wide * (mid - off) - e;
                stroke = min(length(a.x * across.xy + a.y * above.xy), length(b.x * across.xy + b.y * above.xy));
            }
            d = max(d + thick, past);
            col = mix(col, mix(ec, u.eye.rgb, smoothstep(.05, .3, open)), cover(stroke - thick, px) * seen);
            col = mix(col, u.pupil.rgb, cover(d, px) * seen);
            float gl = u.p3.y > .8 ? .24 : .15;                                  // a glint, on the same side in both eyes
            if (dot(abs(u.pupil.rgb - u.fur.rgb), float3(1)) > .1) col = mix(col, float3(1), cover(max(length(e - float2(-.24, .30)) - gl, d), px) * seen);   // none in an eye that is an open ring
        }
    }

    // The open mouth of a cat is flat too, and looks down a little: a half ellipse that hangs from a slightly arched edge under the eyes, with two teeth and a tongue.
    if (isHead && cat && u.p2.x > .03) {
        float3 above = vF * .62 + vU * .785; float facing = vF.z * .785 - vU.z * .62, seen = clamp((facing - .1) / .133, 0.0, 1.0);
        if (seen > 0) {
            float s = u.eyes.w / 8.18, px = aa / s, k = u.p2.x, wide = .55 + .45 * k; float2 o = (p - u.eyes.xy) / s + vF.xy * .27 + vU.xy * 5.71;
            float2 gx = float2(above.y, -above.x) / facing / wide, gy = float2(-vL.y, vL.x) / facing / k, g = float2(dot(o, gx), dot(o, gy)), size = float2(6.19, g.y > 0 ? 1.33 : 8.88), e = g / size;
            float r = max(length(e), 1e-3), edge = (r - 1) * r / length(e.x / size.x * gx + e.y / size.y * gy);
            col = mix(col, float3(.639, .165, .22), cover(edge, px) * seen);
            col = mix(col, float3(.949, .529, .549), cover(max(edge, (length((g + float2(0, 7.18)) / float2(3.73, 2.5)) - 1) * 2.5 * k), px) * seen);
            float teeth = clamp((k - .2) / .8, 0.0, 1.0);                        // the teeth come out once it is a little open
            if (teeth > 0) col = mix(col, float3(1), cover(max(edge, abs(abs(g.x) - 3.41) - .385 * (2.36 + g.y * k / teeth)), px) * seen);
        }
    }

    // Face
    if (isHead && hh > 0 && f > 0) {
        float fa = aa / u.headC.w * 1.2;
        if (u.p2.x > .03 && !cat) {                                             // open mouth, not seen from the side
            float k = u.p2.x * smoothstep(.1, .4, vF.z); float2 g = float2(l, uu + .42);
            float mth = max(length(g / float2(.20, .30 * k)) - 1, (g.y - .12 * k) / .2) * .2;
            col = mix(col, float3(.66, .13, .18), cover(mth, fa));
            col = mix(col, float3(.95, .50, .52), cover(max(mth, (length((g + float2(0, .22 * k)) / float2(.13, .12)) - 1) * .12), fa));
            float tooth = max(abs(abs(l) - .09) - .035 * clamp((g.y + .02) / (.12 * k) , 0.0, 1.0), -g.y - .02);
            col = mix(col, float3(1), cover(max(tooth, mth), fa) * step(.4, k));
        }
        if (u.p2.y >= 0) {                                                      // loading wheel high on the forehead: eight petals, on a ball of their own
            float wr = u.skull.w * .966; float2 wq = (p - u.skull.xy) / wr; float3 wv = float3(wq, sqrt(max(1 - dot(wq, wq), 0.0)));
            float wf = dot(wv, vF), wu = dot(wv, vU); float2 g = float2(dot(wv, vL), wu * .68 - wf * .73);
            float a = atan2(g.x, g.y) / 6.28318, cell = floor(a * 8 + .5), ca = cell / 8 * 6.28318;
            float2 to = float2(sin(ca), cos(ca)); float along = dot(g, to), aside = g.x * to.y - g.y * to.x, on = smoothstep(-.05, .95, 1 - fract(cell / 8 + u.p2.y));
            float3 sc = dot(u.fur.rgb, float3(.33)) > .5 ? float3(.1) : float3(1);
            if (dot(wq, wq) < 1 && wf * .68 + wu * .73 > 0) col = mix(col, sc, cover(length(float2(max(abs(along - .334) - .043, 0.0), aside)) - .07, aa / wr * 1.2) * mix(.2, 1.0, on));
        }
    }
    if ((u.p2.z > 0 || u.p3.z == 1 || u.p3.z == 4) && isHead && vF.z > -.25) { // nose, sits on the muzzle tip
        float reach = u.p3.z == 1 ? 1.34 : (u.p3.z == 4 ? 1.36 : (u.p3.z == 3 ? 1.12 : .97));
        float2 c = u.headC.xy + (vF.xy * reach - vU.xy * (reach > 1.05 ? .24 : .26)) * u.headC.w;
        float2 g = (p - c) / u.headC.w; float3 nc = reach > 1.05 ? float3(.1, .07, .07) : float3(.93, .50, .55);
        float w2 = (reach > 1.05 ? .15 : .085) * max(.55, abs(vF.z)), h2 = reach > 1.05 ? .11 : .06;
        col = mix(col, nc, cover((length(g / float2(w2, h2)) - 1) * h2, aa / u.headC.w));
    }

    return c * (1 - inside) + float4(col, 1) * inside;
}
// Coat markings have hard edges, so pixels where the colour changes are drawn from four samples. A cat of one colour needs only one, which is much less work.
fragment float4 fs(V in [[stage_in]], constant U &u [[buffer(0)]], constant Prim *pr [[buffer(1)]], constant float4 *about [[buffer(2)]], constant ushort *list [[buffer(3)]], constant float4 *edge [[buffer(4)]]) {
    int4 share = int4(in.share); float4 c = shade(in.pos.xy, u, pr, about, list, edge, share); float3 e = fwidth(c.rgb);
    if (u.headU.w == 0 || max(e.x, max(e.y, e.z)) < .06) return c;
    float2 at = in.pos.xy; c = 0; for (int i = 0; i < 4; i++) c += shade(at + (i < 2 ? 1.0 : -1.0) * (i & 1 ? float2(.375, -.125) : float2(-.125, -.375)), u, pr, about, list, edge, share);
    return c * .25;
}
"""

private struct Tile { var box: SIMD4<Float>, share: SIMD4<UInt32> }      // one square of the picture, and its share of the list; as in the shader

final class Renderer {
    static let shared = Renderer()
    let device: MTLDevice
    private let queue: MTLCommandQueue
    private let pipe: MTLRenderPipelineState

    private init() {
        guard let d = MTLCreateSystemDefaultDevice(), let q = d.makeCommandQueue() else { fatalError("Metal is not available on this Mac") }
        device = d; queue = q
        do {
            let lib = try d.makeLibrary(source: shaderSource, options: nil)
            let pd = MTLRenderPipelineDescriptor()
            pd.vertexFunction = lib.makeFunction(name: "vs"); pd.fragmentFunction = lib.makeFunction(name: "fs")
            pd.colorAttachments[0].pixelFormat = .bgra8Unorm
            pipe = try d.makeRenderPipelineState(descriptor: pd)
        } catch { fatalError("Shader: \(error)") }
    }

    /// Cuts the picture into squares and lists what matters in each: first the bones near it, then those whose shadow falls on it, and the thin lines that cross it. A square without any is left out, so most of the picture costs nothing.
    private func cut(_ prims: [Prim], _ lines: [SIMD4<Float>], _ u: Uniforms, _ size: V2) -> (near: [SIMD4<Float>], list: [UInt16], tiles: [Tile]) {
        let side: Float = 12, scale: Float = u.view.x, pixel: Float = 1.5 / scale, up: Float = 2.669
        let light: Bool = u.fur.x + u.fur.y + u.fur.z > 0.45, reach: Float = max(u.p1.y + (light ? 9.5 : 6), 8)      // the outline, what melts into it, and the glow around a light coat
        var near: [SIMD4<Float>] = [], cast: [SIMD4<Float>] = []               // where a bone is and how far it reaches; the same for its shadow, in units of the ground, where up is 2.669 times as far
        for q in prims {
            let thick: Float = max(q.a.w, q.b.w), long: Float = simd_length(q.b.lowHalf - q.a.lowHalf) / 2, flat: Float = min(1, q.low.z, q.low.w)
            let mid: V2 = (q.a.lowHalf + q.b.lowHalf) / 2
            near.append(SIMD4<Float>(mid.x, mid.y, (long + thick) / flat + reach + pixel, 0))
            let ha: Float = max(q.low.x, 0), hb: Float = max(q.low.y, 0), sa: Float = 3.2 + 0.129 * ha, sb: Float = 3.2 + 0.129 * hb
            let a = V2(q.a.x + 0.9 * sa, (q.a.y - 0.9272 * ha) * up), b = V2(q.b.x + 0.9 * sb, (q.b.y - 0.9272 * hb) * up), m: V2 = (a + b) / 2
            cast.append(SIMD4<Float>(m.x, m.y, simd_length(a - b) / 2 + thick + max(sa, sb) + up * pixel, 0))
        }
        let thin: [SIMD4<Float>] = lines.indices.map { i in                    // a line from each point to the next
            let a = lines[i]; if a.w == 0 { return SIMD4<Float>(0, 0, -1, 0) }; let b = lines[i + 1], mid: V2 = (a.lowHalf + b.lowHalf) / 2; return SIMD4<Float>(mid.x, mid.y, simd_length(a.lowHalf - b.lowHalf) / 2 + max(a.z, b.z) + pixel, 0)
        }
        func edge(_ i: Int, _ long: Float) -> Float { Float(i) * side * scale / long * 2 - 1 }
        var list: [UInt16] = [], tiles: [Tile] = [], row: [(n: UInt16, x: Float, half: Float)] = []; list.reserveCapacity(4096); tiles.reserveCapacity(128); row.reserveCapacity(2 * prims.count + lines.count)
        /// What reaches a row of squares, and how far to the left and the right it does.
        func reached(_ all: [SIMD4<Float>], _ low: Float, _ high: Float) {
            for (n, q) in all.enumerated() { let off: Float = max(low - q.y, q.y - high, 0); if off < q.z { row.append((UInt16(n), q.x, sqrt(q.z * q.z - off * off))) } }
        }
        let rows = Int((size.y / scale / side).rounded(.up)), columns = Int((size.x / scale / side).rounded(.up))
        for j in 0..<rows {
            let y: Float = Float(j) * side; row.removeAll(keepingCapacity: true)
            reached(near, y, y + side); let bones = row.count; reached(cast, y * up, (y + side) * up); let shadows = row.count; reached(thin, y, y + side); if row.isEmpty { continue }
            for i in 0..<columns {
                let x: Float = Float(i) * side; var share = SIMD4<UInt32>(repeating: UInt32(list.count))
                for (k, q) in row.enumerated() where q.x + q.half > x && q.x - q.half < x + side { list.append(q.n); let to = UInt32(list.count); if k < bones { share.y = to }; if k < shadows { share.z = to }; share.w = to }
                if share.w > share.x { tiles.append(Tile(box: SIMD4<Float>(edge(i, size.x), edge(j, size.y), edge(i + 1, size.x), edge(j + 1, size.y)), share: share)) }
            }
        }
        return (near, list, tiles)
    }

    private func encode(_ f: RigFrame, to tex: MTLTexture, scale: Float, offset: V2 = V2()) -> MTLCommandBuffer? {
        guard let cb = queue.makeCommandBuffer() else { return nil }
        let rp = MTLRenderPassDescriptor()
        rp.colorAttachments[0].texture = tex; rp.colorAttachments[0].loadAction = .clear; rp.colorAttachments[0].clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 0); rp.colorAttachments[0].storeAction = .store
        guard let e = cb.makeRenderCommandEncoder(descriptor: rp) else { return nil }
        var u = f.u, prims = f.prims, lines = f.lines
        u.view.x = scale; u.view.y = Float(tex.height)
        if offset != V2() {
            for i in prims.indices {
                prims[i].a.x -= offset.x; prims[i].a.y -= offset.y; prims[i].b.x -= offset.x; prims[i].b.y -= offset.y
            }
            for i in lines.indices { lines[i].x -= offset.x; lines[i].y -= offset.y }
            u.headC.x -= offset.x; u.headC.y -= offset.y; u.eyes.x -= offset.x; u.eyes.y -= offset.y; u.skull.x -= offset.x; u.skull.y -= offset.y
        }
        let squares = cut(prims, lines, u, V2(Float(tex.width), Float(tex.height)))
        func buffer<T>(_ v: [T]) -> MTLBuffer? { v.withUnsafeBytes { device.makeBuffer(bytes: $0.baseAddress!, length: $0.count, options: .storageModeShared) } }
        if !squares.tiles.isEmpty {
            e.setRenderPipelineState(pipe)
            e.setVertexBuffer(buffer(squares.tiles), offset: 0, index: 0)
            e.setFragmentBytes(&u, length: MemoryLayout<Uniforms>.stride, index: 0)
            for (i, b) in [buffer(prims), buffer(squares.near), buffer(squares.list), buffer(lines.isEmpty ? [SIMD4()] : lines)].enumerated() { e.setFragmentBuffer(b, offset: 0, index: i + 1) }
            e.drawPrimitives(type: .triangleStrip, vertexStart: 0, vertexCount: 4, instanceCount: squares.tiles.count)
        }
        e.endEncoding()
        return cb
    }

    /// Draws into a layer. While the graphics chip is still at work on the picture before, this one is left out: waiting for it would hold up everything else, and each click would be answered later.
    func draw(_ f: RigFrame, in layer: CAMetalLayer, _ free: DispatchSemaphore) {
        guard layer.drawableSize.width > 1, free.wait(timeout: .now()) == .success else { return }
        guard let dr = layer.nextDrawable(), let cb = encode(f, to: dr.texture, scale: Float(layer.drawableSize.width) / canvasW) else { free.signal(); return }
        cb.addCompletedHandler { _ in free.signal() }
        cb.present(dr); cb.commit()
    }

    /// Still picture. `crop` is in canvas units (origin bottom left).
    func image(_ f: RigFrame, crop: CGRect, scale: CGFloat) -> CGImage? {
        let w = Int(crop.width * scale), h = Int(crop.height * scale)
        let td = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: w, height: h, mipmapped: false)
        td.usage = [.renderTarget, .shaderRead]
        td.storageMode = device.hasUnifiedMemory ? .shared : .managed
        guard let tex = device.makeTexture(descriptor: td), let cb = encode(f, to: tex, scale: Float(scale), offset: V2(Float(crop.minX), Float(crop.minY))) else { return nil }
        if td.storageMode == .managed, let b = cb.makeBlitCommandEncoder() { b.synchronize(resource: tex); b.endEncoding() }
        cb.commit(); cb.waitUntilCompleted()
        var data = [UInt8](repeating: 0, count: w * h * 4)
        tex.getBytes(&data, bytesPerRow: w * 4, from: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0)
        guard let p = CGDataProvider(data: Data(data) as CFData) else { return nil }
        return CGImage(width: w, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: w * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                       bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue), provider: p, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }
}
