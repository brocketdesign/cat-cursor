// The Mac shader, in HLSL.
struct Prim { float4 a, b, sh, up, info; };
struct U { float4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, lineC, inner, acc, p1, p2, p3; };
cbuffer C0 : register(b0) { U u; };
cbuffer C1 : register(b1) { Prim pr[100]; };
float4 vs(uint i : SV_VertexID) : SV_Position { float2 p = float2(i & 2, (i << 1) & 2); return float4(p * 2 - 1, 0, 1); }

float cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }
// Exact distance to a capsule whose ends have different radii.
float cone(float2 p, float2 a, float2 b, float ra, float rb) {
    float2 ba = b - a; float l2 = dot(ba, ba), dr = ra - rb;
    if (l2 <= dr * dr + 1e-4) return min(length(p - a) - ra, length(p - b) - rb);
    float l = sqrt(l2); float2 d = ba / l, q = p - a; float2 w = float2(abs(cross2(d, q)), dot(d, q));
    float s = dr / l, c = sqrt(1 - s * s), k = dot(w, float2(-s, c));
    if (k < 0) return length(w) - ra;
    if (k > c * l) return length(w - float2(0, l)) - rb;
    return dot(w, float2(c, s)) - ra;
}
float smin(float a, float b, float k) { if (k < .01) return min(a, b); float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * .25; }
float cover(float d, float aa) { return clamp(.5 - d / aa, 0.0, 1.0); }
float hash(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 43758.5); }

// Fur grain follows the local surface, so it stays attached during a turn.
float grain(float2 uv) {
    float2 cell = floor(uv), q = frac(uv);
    q = q*q*(3-2*q);
    return lerp(lerp(hash(cell),hash(cell+float2(1,0)),q.x),
                lerp(hash(cell+float2(0,1)),hash(cell+1),q.x),q.y) - .5;
}
float4 shade(float2 at) {
    float s = u.view.x, aa = 1.3 / s;
    float2 p = float2(at.x, u.view.y - at.y) / s;
    int n = int(u.view.z);
    float D = 1e3, best = -1e4, nearest = 1e3, S = 1e3, dh = 1e3, headZ = -1e4, dl = 1e3, legZ = -1e4;
    float runnerZ = -1e4; float3 runnerN = 0;
    float dEar = 1e3, dEar2 = 1e3, contact = 1e3; int win = 0, near = 0; float wt = 0, nt = 0; float3 nrm = float3(0, 0, 1);
    [loop] for (int i = 0; i < n; i++) {
        Prim q = pr[i];
        float d = cone(p, q.a.xy, q.b.xy, q.a.w, q.b.w);
        D = smin(D, d, q.up.w);
        float2 ba = q.b.xy - q.a.xy; float t = clamp(dot(p - q.a.xy, ba) / max(dot(ba, ba), 1e-3), 0.0, 1.0);
        float r = lerp(q.a.w, q.b.w, t), z = lerp(q.a.z, q.b.z, t);
        int part = int(q.info.x);
        if (d < nearest) { nearest = d; near = i; nt = t; }
        if (d < 0) {
            float2 off = p - lerp(q.a.xy, q.b.xy, t); float h = sqrt(max(r * r - dot(off, off), 0.0));
            float zz = z + h;
            if (zz > best) {
                runnerZ = best; runnerN = nrm;
                best = zz; win = i; wt = t; nrm = float3(off,h)/r;
            } else if (zz > runnerZ) { runnerZ = zz; runnerN = float3(off,h)/r; }
        }
        if (part == 2) { if (d < dh) { dh = d; headZ = z; } }
        if ((part == 4 || part == 6) && d > 0 && d < dl) { dl = d; legZ = z; }
        if (part == 8) { if (q.info.w > 0) dEar = min(dEar, d); else dEar2 = min(dEar2, d); }
        // The shadow lies on the ground, so it is as squashed as the ground is.
        float2 gy = float2(1, 2.1); float ds = cone(p * gy, q.sh.xy * gy, q.sh.zw * gy, q.a.w * .85, q.b.w * .85);
        S = smin(S, ds, 6); if (part == 7) contact = min(contact, ds);
    }
    if (best < -9e3) { win = near; wt = nt; }
    Prim w = pr[win];
    int part = int(w.info.x), pat = int(u.p1.x);
    float T = lerp(w.info.y, w.info.z, wt), dorsal = dot(nrm, w.up.xyz);
    float3 vF = u.headF.xyz, vL = u.headL.xyz, vU = u.headU.xyz;
    float2 hq = (p - u.headC.xy) / u.headC.w; float hh = 1 - dot(hq, hq);
    float3 hv = float3(hq, sqrt(max(hh, 0.0)));
    float f = dot(hv, vF), l = dot(hv, vL), uu = dot(hv, vU);
    bool isHead = part == 2 || part == 12;

    bool corgi = u.p3.z == 6;
    if (corgi && best > -9e3 && part != 8 && part != 11)
        nrm = normalize(lerp(nrm,runnerN,.5*(1-smoothstep(0,5,best-runnerZ))));
    float fibre = 0;
    [branch] if (corgi && D < aa) {
        float2 uv = isHead ? float2(l, uu) : float2(nrm.x, nrm.y) + (w.b.xy-w.a.xy)*wt*.055;
        if (part == 8) uv = float2(dot(hq,vL.xy),dot(hq,vU.xy));
        uv.x *= 1.0 - .29 * uv.y;
        fibre = grain(uv * float2(19,6)) + .55 * grain(uv * float2(38,13)) * saturate(s-.5);
    }
    float3 col = u.fur.rgb; float m = 0;
    if (part <= 9 || part == 12) {
        if (pat == 1) {
            float wv = .04 * sin(dorsal * 5);
            if (part == 0 || part == 1) { float b = abs(frac((T + (part == 1 ? .1 : 0.0) + wv) * 3.4) - .5) * 2; m = smoothstep(0.0, .12, b - lerp(1.02, .60, clamp(dorsal * .75 + .55, 0.0, 1.0))); }
            else if (part == 9) { float b = abs(frac(T * 5.5) - .5) * 2; m = smoothstep(.0, .15, b - .5); }
            else if (part >= 3 && part <= 6) { float b = abs(frac(T * 4 + .2) - .5) * 2; m = smoothstep(.0, .15, b - .72) * step(.2, T); }
            else if (part == 2 && hh > 0) {
                float a = max(0.0, 1 - smoothstep(.35, .95, uu));
                [unroll] for (int k = -1; k <= 1; k++) { float len = k == 0 ? .30 : .42; m = max(m, (1 - smoothstep(.03, .065, abs(l - k * .2))) * smoothstep(len, len + .08, uu)); }
                if (abs(l) > .72) m = max(m, 1 - smoothstep(.03, .06, min(abs(uu - .02), abs(uu + .24))));
                
            }
        } else if (pat == 2) {
            if (part == 0) m = smoothstep(.12, .2, -dorsal - .1);
            if (part == 1) m = smoothstep(.0, .1, -dorsal - .15);
            if (part == 7) m = 1;
            if (part == 4 || part == 6) m = smoothstep(.72, .76, T);
            if (part == 9) m = smoothstep(.74, .76, T);
            if (part == 2 && hh > 0 && f > 0) m = max(smoothstep(.0, .06, .50 - length(float2(l * .95, uu + .52))), smoothstep(0.0, .03, .10 - abs(l) - max(0.0, uu) * .12) * step(uu, .7) * step(-.5, uu) * (u.p3.z == 1 ? 0.0 : 1.0));
            if (part == 12) m = step(dorsal, .25);
            if (u.p3.z == 6) {
                if (part == 1 || part == 12) m = 1;
                if (part == 0) m = max(m, smoothstep(.72, .79, T));
                if (part == 2) {
                    float blaze = .115 + .34 * smoothstep(.04, .46, -uu) + .06 * smoothstep(.32, .85, uu);
                    float jaw = -uu - .15 * abs(l) + .035 * fibre;
                    m = max(smoothstep(.32,.54,jaw), (1-smoothstep(blaze-.04, blaze+.055, abs(l+.025)+.045*fibre))*smoothstep(-.1,.25,f));
                }
                if (part == 0) {
                    float bib = T + .12 * (1-dorsal) + .035 * fibre;
                    m = max(smoothstep(.83,1.01,bib),smoothstep(.28,.62,-dorsal));
                }
                if (part == 4 || part == 6) {
                    m = smoothstep(.48,.74,T+.035*fibre);
                }
            }
        } else if (pat == 3) {
            if (part == 0) m = step(.42, sin(T * 6.5 + 1.2) * .7 + dorsal * .75);
            if (part == 2 && hh > 0) m = step(.0, l * 1.1 + uu * .55 - .28 + .06 * sin(uu * 9));
            if (part == 8) m = w.info.w > 0 ? 1 : 0;
            if (part == 9) m = step(.35, T);
            if (part == 5) m = step(T, .3);
            if (u.p3.z == 4 && part == 8) m = 1;
        } else if (pat == 4) {
            if (part >= 7 && part <= 9) m = 1;
            if (part == 4 || part == 6) m = smoothstep(.45, 1.0, T);
            if (part == 2 && hh > 0) m = 1 - smoothstep(.45, .95, length(float2(l, uu + .22)) + (f < 0 ? 1.0 : 0.0));
            if (part == 12) m = 1;
        } else if (pat == 5) {
            float2 g = part == 2 ? float2(l, uu) * 2.6 + 7 : float2(T * 4 + part * 3.1, dorsal * 2.1 + 9);
            float2 c = floor(g), o = frac(g) - .5; float r = hash(c);
            m = r > .3 ? 1 - smoothstep(.2, .28, length(o - (r - .5) * .3)) : 0;
            if (part == 2 && f > .3 && uu < .25) m = 0;
            if (part == 7) m = 0;
        }
        col = lerp(col, u.fur2.rgb, clamp(m, 0.0, 1.0));
        if (u.p3.z == 6 && u.p3.w == 1 && (part == 0 || part == 3)) {
            float hem = part == 0 ? .2 + T * .61 : .7 - T * .55;
            float3 knit = u.acc.rgb * (.86 + .14 * saturate(nrm.y + .6));
            col = lerp(col, knit, smoothstep(.14, .18, hem) * (1 - smoothstep(.78, .84, hem)));
            col = lerp(col, u.fur2.rgb, 1 - smoothstep(.012, .03, abs(hem - .27)));
        }
        if (u.p3.z == 1 && part == 7) col = u.inner.rgb;                       // fox socks
        if (u.p3.z == 3 && part == 12) col = u.fur2.rgb;                       // bear muzzle
        if (part == 8 && u.p3.z != 4) {                                        // inside of the ear
            float d = w.info.w > 0 ? dEar : dEar2, low = u.p3.z == 3 ? 1.0 : smoothstep(.12, .5, T);
            if (corgi) {
                float height = dot(hq,vU.xy);
                float cavity = smoothstep(.42,.92,height)*(1-smoothstep(-4.7,-1.6,d+.5*fibre));
                col = lerp(col,u.inner.rgb,cavity*smoothstep(.05,.44,vF.z));
                col += float3(.12,.065,.03)*smoothstep(1.05,1.55,height);
            } else col = lerp(col, u.inner.rgb, cover(d + 2.9, aa * 2) * smoothstep(.15, .4, vF.z) * low);
        }
    } else if (part == 10) col = u.acc.rgb * lerp(.86, 1.0, clamp(nrm.y + .7, 0.0, 1.0));
    else if (part == 11) col = float3(.985, .98, .96) * lerp(.9, 1.0, clamp(nrm.y + .8, 0.0, 1.0));
    if (part == 11 && u.p2.z < 5 && u.p3.w == 1) col = float3(.95, .75, .25) * lerp(.8, 1.05, clamp(nrm.y + .7, 0.0, 1.0));

    // Gently darker towards the ground, which gives light coats some volume
    col *= lerp(float3(.945, .925, .90), ((float3)(1)), smoothstep(-3.0, -.6, (p.y - u.headC.y) / u.headC.w));

    [branch] if (corgi) {
        float3 normal = part == 2 ? normalize(lerp(nrm, hv, .68)) : nrm;
        if (part == 8) normal = float3(-.18,.22,.85);
        float light = saturate(dot(normal, float3(-.43,.69,.58))*.5+.5);
        float edge = pow(saturate(1-normal.z), 3);
        col *= lerp(float3(.69,.57,.51),float3(1.12,1.08,1.03),light);
        col += float3(.12,.085,.052)*edge + fibre*(part == 10 ? .035 : .062);
        if (part == 8) {
            float hollow = smoothstep(.46,.92,dot(hq,vU.xy)) * smoothstep(.25,.75,vF.z);
            col *= 1 - .25*hollow*(1-smoothstep(-6,-2,nearest));
            col += float3(.13,.065,.045)*hollow*saturate(nrm.y+.4);
        }
        if (part == 2) {
            float socket = length(float2(abs(l)-.43,uu-.035));
            col *= 1-.25*(1-smoothstep(.18,.36,socket));
            float brow = length(float2((abs(l)-.47)*.72,uu-.32));
            col = lerp(col, u.fur2.rgb, .32*(1-smoothstep(.02,.18,brow))*smoothstep(.2,.7,f));
        }
        if (part == 1 || part == 0 || part == 3)
            col *= 1 - .21*(1-smoothstep(0,7,dh))*smoothstep(-5,8,headZ-best);
        if (part == 10) col += .055*sin(T*12+normal.x*4)*saturate(normal.z);
        if (part == 11 && u.p3.w == 3) col = lerp(col, float3(1,.975,.935),.32);
    }
    // Soft crease where the head or a leg overlaps the body
    if (!corgi && !isHead && part != 8 && part < 10 && headZ > best && dh > 0) col = lerp(col, u.lineC.rgb, cover(abs(dh - .5) - .3, aa) * .85 * smoothstep(.12, .4, vF.z) * smoothstep(-.35, .75, dot(normalize(p - u.headC.xy), normalize(float2(-vF.x, -.45)))));
    if (!corgi && part < 8 && !isHead && legZ + 2 > best && dl < 2) col = lerp(col, u.lineC.rgb, cover(abs(dl - .4) - .25, aa) * .55);

    // Face
    if (isHead && hh > 0 && f > 0) {
        float es = .245 * u.p2.w, ex = .43;
        float2 e = float2(abs(l) - ex, uu - .03) / es; float fw = max(aa / u.headC.w / es * 1.1 / max(.3, abs(f)), .02);
        if (abs(l) < 1) {
            int mode = int(u.p1.z); float open = u.p1.w;
            if (mode == 0 && open < .25) mode = 2;
            if (mode == 0) {
                float2 g = float2(e.x, e.y / lerp(.4, 1.0, open)); float r = length(g);
                col = lerp(col, u.eye.rgb, cover(r - 1, fw));
                col = lerp(col, u.pupil.rgb, cover(r - u.p3.y, fw));
                if (corgi) {
                    float3 iris = lerp(u.eye.rgb, float3(.54,.30,.13), saturate(-g.y)*.85);
                    float3 glass = lerp(iris,u.pupil.rgb,cover(r-.72*u.p3.y,fw));
                    glass = lerp(glass,float3(.056,.038,.033),smoothstep(.81,1,r));
                    glass += float3(.17,.21,.26)*smoothstep(.04,.72,g.y);
                    glass += .6*cover(length(g-float2(.32,-.28))-.095,fw);
                    col = lerp(col,glass,cover(r-1,fw));
                }
                float gl = u.p3.y > .8 ? .24 : .15;                              // a glint, on the same side in both eyes
                col = lerp(col, ((float3)(1)), cover(length(g - float2(-.24, .30)) - gl, fw));
            } else if (mode == 3) {
                float r = length(e), a = atan2(e.y, e.x) / 6.28318 * (l > 0 ? 1 : -1);
                float sp = abs(frac(r * 2.1 - a - u.view.w * 1.5) - .5) * 2;
                col = lerp(col, u.eye.rgb, cover(r - 1.05, fw) * smoothstep(.35, .6, sp));
            } else {
                float sg = mode == 1 ? 1 : -1; float2 g = float2(e.x, (e.y * sg + .45));
                float arc = max(abs(length(g) - 1) - .17, -(g.y - .25));
                float3 ec = dot(abs(u.eye.rgb - u.fur.rgb), ((float3)(1))) > .5 && u.p3.y < .8 ? u.eye.rgb : u.pupil.rgb;
                if (dot(abs(ec - u.fur.rgb), ((float3)(1))) < .3) ec = u.eye.rgb;
                col = lerp(col, ec, cover(arc, fw));
            }
        }
        float fa = aa / u.headC.w * 1.2;
        if (u.p2.x > .03) {                                                     // open mouth
            float k = u.p2.x; float2 g = float2(l, uu + .42);
            float mth = max(length(g / float2(.20, .30 * k)) - 1, (g.y - .12 * k) / .2) * .2;
            col = lerp(col, float3(.66, .13, .18), cover(mth, fa));
            col = lerp(col, float3(.95, .50, .52), cover(max(mth, (length((g + float2(0, .22 * k)) / float2(.13, .12)) - 1) * .12), fa));
            float tooth = max(abs(abs(l) - .09) - .035 * clamp((g.y + .02) / (.12 * k) , 0.0, 1.0), -g.y - .02);
            col = lerp(col, ((float3)(1)), cover(max(tooth, mth), fa) * step(.4, k));
        }
        if (u.p2.y >= 0) {                                                      // loading spinner on the forehead
            float2 g = float2(l, uu - .52); float r = length(g), a = atan2(g.x, g.y) / 6.28318;
            float cell = floor(a * 8 + .5), ca = cell / 8 * 6.28318; float2 c = float2(sin(ca), cos(ca)) * .155;
            float on = frac(cell / 8 - u.p2.y);
            float3 sc = dot(u.fur.rgb, ((float3)(.33))) > .5 ? ((float3)(.1)) : ((float3)(1));
            col = lerp(col, sc, cover(length(g - c) - .036, fa) * lerp(.15, 1.0, on * on) * step(r, .3));
        }
    }
    if ((u.p2.z > 0 || u.p3.z == 1 || u.p3.z == 4 || u.p3.z == 6) && isHead && vF.z > -.25) { // nose, sits on the muzzle tip
        float reach = u.p3.z == 1 ? 1.34 : (u.p3.z == 6 ? 1.26 : u.p3.z == 4 ? 1.36 : (u.p3.z == 3 ? 1.12 : .97));
        float2 c = u.headC.xy + (vF.xy * reach - vU.xy * (reach > 1.05 ? .24 : .26)) * u.headC.w;
        float2 g = (p - c) / u.headC.w; float3 nc = reach > 1.05 ? float3(.1, .07, .07) : float3(.93, .50, .55);
        float w2 = (reach > 1.05 ? .15 : .085) * max(.55, abs(vF.z)), h2 = reach > 1.05 ? .11 : .06;
        if (u.p3.z == 6) { w2 *= 1.52; h2 *= 1.53;
            float2 nose = g/float2(w2,h2);
            w2 *= 1+.18*clamp(nose.y,-1,1);
            nc = float3(.083,.069,.074)+.14*smoothstep(-.1,.85,nose.y);
            nc += .21*(1-smoothstep(.0,.47,length((nose-float2(-.14,.52))*float2(.66,1.7))));
            nc *= .28+.72*smoothstep(.11,.29,length(float2(abs(nose.x)-.48,nose.y+.17)));
            if (u.p2.x < .03 && vF.z > .35) {
                float2 mouth = float2(dot(g,vL.xy)/max(.5,length(vL.xy)),dot(g,vU.xy));
                float smile = abs(mouth.y+.225-1.45*mouth.x*mouth.x);
                float stroke = min(max(smile,abs(mouth.x)-.188),max(abs(mouth.x),abs(mouth.y+.17)-.08));
                col = lerp(col,float3(.24,.13,.10),.74*cover(stroke-.014,aa/u.headC.w));
            } }
        col = lerp(col, nc, cover((length(g / float2(w2, h2)) - 1) * h2, aa / u.headC.w));
    }

    float inside = cover(D, aa), ow = u.p1.y, rim = cover(D - ow, aa);
    float shadow = u.p3.x * (.85 * smoothstep(9.0, -12.0, S) + .75 * smoothstep(8.0, -5.0, contact));
    float halo = .10 * smoothstep(ow + 3.5, ow, D);                             // keeps the white edge readable on white pages
    float4 c = float4(0, 0, 0, max(shadow, halo));
    c = c * (1 - rim) + float4(u.outline.rgb, 1) * rim;
    c = c * (1 - inside) + float4(col, 1) * inside;
    return c;
}
// Coat markings have hard edges, so pixels where the colour changes are drawn from four samples.
float4 fs(float4 pos : SV_Position) : SV_Target {
    float4 c = shade(pos.xy); float3 e = fwidth(c.rgb);
    if (max(e.x, max(e.y, e.z)) < (u.p3.z == 6 ? .034 : .06) && (u.p3.z != 6 || fwidth(c.a) <= .02)) return c;
    return (shade(pos.xy + float2(-.125, -.375)) + shade(pos.xy + float2(.375, -.125)) + shade(pos.xy + float2(-.375, .125)) + shade(pos.xy + float2(.125, .375))) * .25;
}
