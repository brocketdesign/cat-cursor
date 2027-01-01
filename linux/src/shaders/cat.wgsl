// Port of Cat Cursor's SDF capsule shader (Sources/Renderer.swift + windows/cat.hlsl) to WGSL.
// Renders into a positioned quad covering the cat's bounding box in screen space.

struct Prim {
    a: vec4<f32>,    // x, y, depth, radius
    b: vec4<f32>,    // x, y, depth, radius
    sh: vec4<f32>,   // shadow endpoints on ground (ga.xy, gb.xy)
    up: vec4<f32>,   // dorsal/forward dir in view space, w = smin blend softness
    info: vec4<f32>, // part, t0, t1, ear side (1 or -1)
};

struct Uniforms {
    view: vec4<f32>,    // px per unit, canvas height px, prim count, time
    headC: vec4<f32>,   // head center (x, y, z) in canvas units, w = R
    headF: vec4<f32>,
    headL: vec4<f32>,
    headU: vec4<f32>,
    fur: vec4<f32>,
    fur2: vec4<f32>,
    eye: vec4<f32>,
    pupil: vec4<f32>,
    outline: vec4<f32>,
    lineC: vec4<f32>,
    inner: vec4<f32>,
    acc: vec4<f32>,
    p1: vec4<f32>,      // pattern, outline width, eye mode, eye open
    p2: vec4<f32>,      // mouth, spinner (-1 = none), nose, eye size
    p3: vec4<f32>,      // shadow alpha, pupil size, animal index, unused
    quad: vec4<f32>,    // quad origin x, y (in target px), quad size w, h (in target px)
    screen: vec4<f32>,  // target width px, target height px, opacity, unused
};

@group(0) @binding(0) var<uniform> u: Uniforms;
@group(0) @binding(1) var<storage, read> pr: array<Prim>;

struct VsOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) local_px: vec2<f32>, // pixel coord inside the cat quad (origin top-left)
};

@vertex
fn vs(@builtin(vertex_index) i: u32) -> VsOut {
    // 2 triangles covering [0,1]x[0,1]
    var corners = array<vec2<f32>, 6>(
        vec2<f32>(0.0, 0.0),
        vec2<f32>(1.0, 0.0),
        vec2<f32>(0.0, 1.0),
        vec2<f32>(1.0, 0.0),
        vec2<f32>(1.0, 1.0),
        vec2<f32>(0.0, 1.0),
    );
    let uv = corners[i];
    let local_px = uv * u.quad.zw;
    let screen_px = u.quad.xy + local_px;
    let ndc_x = (screen_px.x / u.screen.x) * 2.0 - 1.0;
    let ndc_y = 1.0 - (screen_px.y / u.screen.y) * 2.0;
    var out: VsOut;
    out.pos = vec4<f32>(ndc_x, ndc_y, 0.0, 1.0);
    out.local_px = local_px;
    return out;
}

fn cross2(a: vec2<f32>, b: vec2<f32>) -> f32 {
    return a.x * b.y - a.y * b.x;
}

// Exact distance to a capsule whose ends have different radii.
fn cone(p: vec2<f32>, a: vec2<f32>, b: vec2<f32>, ra: f32, rb: f32) -> f32 {
    let ba = b - a;
    let l2 = dot(ba, ba);
    let dr = ra - rb;
    if (l2 <= dr * dr + 1e-4) {
        return min(length(p - a) - ra, length(p - b) - rb);
    }
    let l = sqrt(l2);
    let d = ba / l;
    let q = p - a;
    let w = vec2<f32>(abs(cross2(d, q)), dot(d, q));
    let s = dr / l;
    let c = sqrt(max(1.0 - s * s, 0.0));
    let k = dot(w, vec2<f32>(-s, c));
    if (k < 0.0) {
        return length(w) - ra;
    }
    if (k > c * l) {
        return length(w - vec2<f32>(0.0, l)) - rb;
    }
    return dot(w, vec2<f32>(c, s)) - ra;
}

fn smin(a: f32, b: f32, k: f32) -> f32 {
    if (k < 0.01) {
        return min(a, b);
    }
    let h = max(k - abs(a - b), 0.0) / k;
    return min(a, b) - h * h * k * 0.25;
}

fn cover(d: f32, aa: f32) -> f32 {
    return clamp(0.5 - d / aa, 0.0, 1.0);
}

fn hash2(p: vec2<f32>) -> f32 {
    return fract(sin(dot(p, vec2<f32>(41.3, 289.1))) * 43758.5);
}

fn shade(at: vec2<f32>) -> vec4<f32> {
    let s = u.view.x;
    let aa = 1.3 / max(s, 0.01);
    let p = vec2<f32>(at.x, u.view.y - at.y) / s;
    let n = i32(u.view.z);
    if (n <= 0) {
        return vec4<f32>(0.0);
    }

    var D: f32 = 1e3;
    var best: f32 = -1e4;
    var nearest: f32 = 1e3;
    var S: f32 = 1e3;
    var dh: f32 = 1e3;
    var headZ: f32 = -1e4;
    var dl: f32 = 1e3;
    var legZ: f32 = -1e4;
    var dEar: f32 = 1e3;
    var dEar2: f32 = 1e3;
    var contact: f32 = 1e3;
    var win: i32 = 0;
    var near_i: i32 = 0;
    var wt: f32 = 0.0;
    var nt: f32 = 0.0;
    var nrm = vec3<f32>(0.0, 0.0, 1.0);

    for (var i: i32 = 0; i < n; i = i + 1) {
        let q = pr[i];
        let d = cone(p, q.a.xy, q.b.xy, q.a.w, q.b.w);
        D = smin(D, d, q.up.w);
        let ba = q.b.xy - q.a.xy;
        let t = clamp(dot(p - q.a.xy, ba) / max(dot(ba, ba), 1e-3), 0.0, 1.0);
        let r = mix(q.a.w, q.b.w, t);
        let z = mix(q.a.z, q.b.z, t);
        let part = i32(q.info.x);
        if (d < nearest) {
            nearest = d;
            near_i = i;
            nt = t;
        }
        if (d < 0.0) {
            let off = p - mix(q.a.xy, q.b.xy, t);
            let h = sqrt(max(r * r - dot(off, off), 0.0));
            let zz = z + h;
            if (zz > best) {
                best = zz;
                win = i;
                wt = t;
                nrm = vec3<f32>(off, h) / max(r, 1e-4);
            }
        }
        if (part == 2) {
            if (d < dh) {
                dh = d;
                headZ = z;
            }
        }
        if ((part == 4 || part == 6) && d > 0.0 && d < dl) {
            dl = d;
            legZ = z;
        }
        if (part == 8) {
            if (q.info.w > 0.0) {
                dEar = min(dEar, d);
            } else {
                dEar2 = min(dEar2, d);
            }
        }
        let gy = vec2<f32>(1.0, 2.1);
        let ds = cone(p * gy, q.sh.xy * gy, q.sh.zw * gy, q.a.w * 0.85, q.b.w * 0.85);
        S = smin(S, ds, 6.0);
        if (part == 7) {
            contact = min(contact, ds);
        }
    }
    if (best < -9e3) {
        win = near_i;
        wt = nt;
    }

    let w = pr[win];
    let part = i32(w.info.x);
    let pat = i32(u.p1.x);
    let T = mix(w.info.y, w.info.z, wt);
    let dorsal = dot(nrm, w.up.xyz);
    let vF = u.headF.xyz;
    let vL = u.headL.xyz;
    let vU = u.headU.xyz;
    let hq = (p - u.headC.xy) / u.headC.w;
    let hh = 1.0 - dot(hq, hq);
    let hv = vec3<f32>(hq, sqrt(max(hh, 0.0)));
    let f = dot(hv, vF);
    let l = dot(hv, vL);
    let uu = dot(hv, vU);
    let isHead = part == 2 || part == 12;

    var col = u.fur.rgb;
    var m: f32 = 0.0;
    if (part <= 9 || part == 12) {
        if (pat == 1) {
            let wv = 0.04 * sin(dorsal * 5.0);
            if (part == 0 || part == 1) {
                var off_t: f32 = 0.0;
                if (part == 1) { off_t = 0.1; }
                let b = abs(fract((T + off_t + wv) * 3.4) - 0.5) * 2.0;
                m = smoothstep(0.0, 0.12, b - mix(1.02, 0.60, clamp(dorsal * 0.75 + 0.55, 0.0, 1.0)));
            } else if (part == 9) {
                let b = abs(fract(T * 5.5) - 0.5) * 2.0;
                m = smoothstep(0.0, 0.15, b - 0.5);
            } else if (part >= 3 && part <= 6) {
                let b = abs(fract(T * 4.0 + 0.2) - 0.5) * 2.0;
                m = smoothstep(0.0, 0.15, b - 0.72) * step(0.2, T);
            } else if (part == 2 && hh > 0.0) {
                for (var k: i32 = -1; k <= 1; k = k + 1) {
                    var len_k: f32 = 0.42;
                    if (k == 0) { len_k = 0.30; }
                    m = max(m, (1.0 - smoothstep(0.03, 0.065, abs(l - f32(k) * 0.2))) * smoothstep(len_k, len_k + 0.08, uu));
                }
                if (abs(l) > 0.72) {
                    m = max(m, 1.0 - smoothstep(0.03, 0.06, min(abs(uu - 0.02), abs(uu + 0.24))));
                }
            }
        } else if (pat == 2) {
            if (part == 0) { m = smoothstep(0.12, 0.2, -dorsal - 0.1); }
            if (part == 1) { m = smoothstep(0.0, 0.1, -dorsal - 0.15); }
            if (part == 7) { m = 1.0; }
            if (part == 4 || part == 6) { m = smoothstep(0.72, 0.76, T); }
            if (part == 9) { m = smoothstep(0.74, 0.76, T); }
            if (part == 2 && hh > 0.0 && f > 0.0) {
                var stripe_mask: f32 = 1.0;
                if (u.p3.z == 1.0) { stripe_mask = 0.0; }
                m = max(
                    smoothstep(0.0, 0.06, 0.50 - length(vec2<f32>(l * 0.95, uu + 0.52))),
                    smoothstep(0.0, 0.03, 0.10 - abs(l) - max(0.0, uu) * 0.12) * step(uu, 0.7) * step(-0.5, uu) * stripe_mask
                );
            }
            if (part == 12) { m = step(dorsal, 0.25); }
        } else if (pat == 3) {
            if (part == 0) { m = step(0.42, sin(T * 6.5 + 1.2) * 0.7 + dorsal * 0.75); }
            if (part == 2 && hh > 0.0) { m = step(0.0, l * 1.1 + uu * 0.55 - 0.28 + 0.06 * sin(uu * 9.0)); }
            if (part == 8) {
                if (w.info.w > 0.0) { m = 1.0; } else { m = 0.0; }
            }
            if (part == 9) { m = step(0.35, T); }
            if (part == 5) { m = step(T, 0.3); }
            if (u.p3.z == 4.0 && part == 8) { m = 1.0; }
        } else if (pat == 4) {
            if (part >= 7 && part <= 9) { m = 1.0; }
            if (part == 4 || part == 6) { m = smoothstep(0.45, 1.0, T); }
            if (part == 2 && hh > 0.0) {
                var back_off: f32 = 0.0;
                if (f < 0.0) { back_off = 1.0; }
                m = 1.0 - smoothstep(0.45, 0.95, length(vec2<f32>(l, uu + 0.22)) + back_off);
            }
            if (part == 12) { m = 1.0; }
        } else if (pat == 5) {
            var g = vec2<f32>(T * 4.0 + f32(part) * 3.1, dorsal * 2.1 + 9.0);
            if (part == 2) { g = vec2<f32>(l, uu) * 2.6 + 7.0; }
            let c = floor(g);
            let o = fract(g) - 0.5;
            let r = hash2(c);
            if (r > 0.3) {
                m = 1.0 - smoothstep(0.2, 0.28, length(o - (r - 0.5) * 0.3));
            } else {
                m = 0.0;
            }
            if (part == 2 && f > 0.3 && uu < 0.25) { m = 0.0; }
            if (part == 7) { m = 0.0; }
        } else if (pat >= 6) {
            if (part <= 1 || (part >= 3 && part <= 7)) { m = 1.0; }
            if (part == 2 && hh > 0.0 && f > 0.0) {
                let se = aa / u.headC.w;
                if (pat == 6) {
                    m = cover(max(abs(uu - 0.03) - 0.27 + 0.10 * abs(l) - 0.05 * smoothstep(0.12, 0.0, abs(l)), abs(l) - 0.93), se * 1.5);
                } else {
                    m = 1.0 - cover(length(vec2<f32>(l * 0.92, uu + 0.62)) - 0.46, se * 1.5);
                }
            } else if (part == 2 && pat == 7) {
                m = 1.0;
            }
            if (part == 2 && pat == 6 && hh > 0.0 && f <= 0.0) {
                m = 1.0 - smoothstep(0.08, 0.12, abs(uu - 0.03));
            }
            if (part == 8 && pat == 7) { m = 1.0; }
        }
        col = mix(col, u.fur2.rgb, clamp(m, 0.0, 1.0));
        if (pat >= 6) {
            var ac: f32 = 0.0;
            if (part == 7) {
                ac = 1.0;
            } else if (part == 4 || part == 6) {
                ac = smoothstep(0.70, 0.74, T);
            } else if (part == 0) {
                ac = 1.0 - smoothstep(0.055, 0.075, abs(T - 0.30));
            }
            col = mix(col, u.acc.rgb, ac);
        }
        if (u.p3.z == 1.0 && part == 7 && pat < 6) { col = u.inner.rgb; }
        if (u.p3.z == 3.0 && part == 12) { col = u.fur2.rgb; }
        if (part == 8 && u.p3.z != 4.0) {
            var d = dEar2;
            if (w.info.w > 0.0) { d = dEar; }
            var low = smoothstep(0.12, 0.5, T);
            if (u.p3.z == 3.0) { low = 1.0; }
            col = mix(col, u.inner.rgb, cover(d + 2.9, aa * 2.0) * smoothstep(0.15, 0.4, vF.z) * low);
        }
    } else if (part == 10) {
        col = u.acc.rgb * mix(0.86, 1.0, clamp(nrm.y + 0.7, 0.0, 1.0));
    } else if (part == 11) {
        col = vec3<f32>(0.985, 0.98, 0.96) * mix(0.9, 1.0, clamp(nrm.y + 0.8, 0.0, 1.0));
    }

    // Gently darker towards the ground
    col = col * mix(vec3<f32>(0.945, 0.925, 0.90), vec3<f32>(1.0), smoothstep(-3.0, -0.6, (p.y - u.headC.y) / u.headC.w));

    // Soft crease where head or leg overlaps body
    if (!isHead && part != 8 && part < 10 && headZ > best && dh > 0.0) {
        let dir1 = normalize(p - u.headC.xy + vec2<f32>(1e-5));
        let dir2 = normalize(vec2<f32>(-vF.x, -0.45));
        col = mix(col, u.lineC.rgb, cover(abs(dh - 0.5) - 0.3, aa) * 0.85 * smoothstep(0.12, 0.4, vF.z) * smoothstep(-0.35, 0.75, dot(dir1, dir2)));
    }
    if (part < 8 && !isHead && legZ + 2.0 > best && dl < 2.0) {
        col = mix(col, u.lineC.rgb, cover(abs(dl - 0.4) - 0.25, aa) * 0.55);
    }

    // Face
    if (isHead && hh > 0.0 && f > 0.0) {
        let es = 0.245 * u.p2.w;
        let ex = 0.43;
        let e = vec2<f32>(abs(l) - ex, uu - 0.03) / es;
        let fw = max(aa / u.headC.w / es * 1.1 / max(0.3, abs(f)), 0.02);
        if (abs(l) < 1.0) {
            var mode = i32(u.p1.z);
            let open = u.p1.w;
            if (mode == 0 && open < 0.25) { mode = 2; }
            if (mode == 0) {
                let g = vec2<f32>(e.x, e.y / mix(0.4, 1.0, open));
                let r = length(g);
                col = mix(col, u.eye.rgb, cover(r - 1.0, fw));
                col = mix(col, u.pupil.rgb, cover(r - u.p3.y, fw));
                var gl: f32 = 0.15;
                if (u.p3.y > 0.8) { gl = 0.24; }
                col = mix(col, vec3<f32>(1.0), cover(length(g - vec2<f32>(-0.24, 0.30)) - gl, fw));
            } else if (mode == 3) {
                let r = length(e);
                var sign_l: f32 = -1.0;
                if (l > 0.0) { sign_l = 1.0; }
                let a = atan2(e.y, e.x) / 6.28318 * sign_l;
                let sp = abs(fract(r * 2.1 - a - u.view.w * 1.5) - 0.5) * 2.0;
                col = mix(col, u.eye.rgb, cover(r - 1.05, fw) * smoothstep(0.35, 0.6, sp));
            } else {
                var sg: f32 = -1.0;
                if (mode == 1) { sg = 1.0; }
                let g = vec2<f32>(e.x, e.y * sg + 0.45);
                let arc = max(abs(length(g) - 1.0) - 0.17, -(g.y - 0.25));
                var ec = u.pupil.rgb;
                if (dot(abs(u.eye.rgb - u.fur.rgb), vec3<f32>(1.0)) > 0.5 && u.p3.y < 0.8) {
                    ec = u.eye.rgb;
                }
                if (dot(abs(ec - u.fur.rgb), vec3<f32>(1.0)) < 0.3) {
                    ec = u.eye.rgb;
                }
                col = mix(col, ec, cover(arc, fw));
            }
        }
        let fa = aa / u.headC.w * 1.2;
        if (u.p2.x > 0.03) {
            let k = u.p2.x;
            let g = vec2<f32>(l, uu + 0.42);
            let mth = max(length(g / vec2<f32>(0.20, 0.30 * k)) - 1.0, (g.y - 0.12 * k) / 0.2) * 0.2;
            col = mix(col, vec3<f32>(0.66, 0.13, 0.18), cover(mth, fa));
            col = mix(col, vec3<f32>(0.95, 0.50, 0.52), cover(max(mth, (length((g + vec2<f32>(0.0, 0.22 * k)) / vec2<f32>(0.13, 0.12)) - 1.0) * 0.12), fa));
            let tooth = max(abs(abs(l) - 0.09) - 0.035 * clamp((g.y + 0.02) / (0.12 * k), 0.0, 1.0), -g.y - 0.02);
            col = mix(col, vec3<f32>(1.0), cover(max(tooth, mth), fa) * step(0.4, k));
        }
        if (u.p2.y >= 0.0) {
            let g = vec2<f32>(l, uu - 0.52);
            let r = length(g);
            let a = atan2(g.x, g.y) / 6.28318;
            let cell = floor(a * 8.0 + 0.5);
            let ca = cell / 8.0 * 6.28318;
            let c = vec2<f32>(sin(ca), cos(ca)) * 0.155;
            let on = fract(cell / 8.0 - u.p2.y);
            var sc = vec3<f32>(1.0);
            if (dot(u.fur.rgb, vec3<f32>(0.33)) > 0.5) { sc = vec3<f32>(0.1); }
            col = mix(col, sc, cover(length(g - c) - 0.036, fa) * mix(0.15, 1.0, on * on) * step(r, 0.3));
        }
    }

    // Nose
    if ((u.p2.z > 0.0 || u.p3.z == 1.0 || u.p3.z == 4.0) && isHead && vF.z > -0.25) {
        var reach: f32 = 0.97;
        if (u.p3.z == 1.0) { reach = 1.34; }
        else if (u.p3.z == 4.0) { reach = 1.36; }
        else if (u.p3.z == 3.0) { reach = 1.12; }
        let c = u.headC.xy + (vF.xy * reach - vU.xy * select(0.26, 0.24, reach > 1.05)) * u.headC.w;
        let g = (p - c) / u.headC.w;
        let nc = select(vec3<f32>(0.93, 0.50, 0.55), vec3<f32>(0.1, 0.07, 0.07), reach > 1.05);
        let w2 = select(0.085, 0.15, reach > 1.05) * max(0.55, abs(vF.z));
        let h2 = select(0.06, 0.11, reach > 1.05);
        col = mix(col, nc, cover((length(g / vec2<f32>(w2, h2)) - 1.0) * h2, aa / u.headC.w));
    }

    let inside = cover(D, aa);
    let ow = u.p1.y;
    let rim = cover(D - ow, aa);
    let shadow = u.p3.x * (0.85 * smoothstep(9.0, -12.0, S) + 0.75 * smoothstep(8.0, -5.0, contact));
    let halo = 0.10 * smoothstep(ow + 3.5, ow, D);
    var c = vec4<f32>(0.0, 0.0, 0.0, max(shadow, halo));
    c = c * (1.0 - rim) + vec4<f32>(u.outline.rgb, 1.0) * rim;
    c = c * (1.0 - inside) + vec4<f32>(col, 1.0) * inside;
    return c * u.screen.z;
}

@fragment
fn fs(in: VsOut) -> @location(0) vec4<f32> {
    let c = shade(in.local_px);
    let e = fwidth(c.rgb);
    if (max(e.x, max(e.y, e.z)) < 0.06) {
        return c;
    }
    return (
        shade(in.local_px + vec2<f32>(-0.125, -0.375)) +
        shade(in.local_px + vec2<f32>(0.375, -0.125)) +
        shade(in.local_px + vec2<f32>(-0.375, 0.125)) +
        shade(in.local_px + vec2<f32>(0.125, 0.375))
    ) * 0.25;
}
