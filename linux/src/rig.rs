use bytemuck::{Pod, Zeroable};
use std::f32::consts::PI;
use crate::math::{clamp01, hex_rgba, V2, V3};
use crate::pose::{EyeMode, Pose};
use crate::style::{Accessory, Animal, Style};

pub const CANVAS_W: f32 = 240.0;
pub const CANVAS_H: f32 = 220.0;
pub const ORIGIN_U: V2 = V2::new(120.0, 58.0);
pub const CAM_S: f32 = 0.42;
pub const CAM_C: f32 = 0.9075;

#[derive(Clone, Copy, Debug, Default, Pod, Zeroable)]
#[repr(C)]
pub struct Prim {
    pub a: [f32; 4],
    pub b: [f32; 4],
    pub sh: [f32; 4],
    pub up: [f32; 4],
    pub info: [f32; 4],
}

#[derive(Clone, Copy, Debug, Default, Pod, Zeroable)]
#[repr(C)]
pub struct Uniforms {
    pub view: [f32; 4],
    pub head_c: [f32; 4],
    pub head_f: [f32; 4],
    pub head_l: [f32; 4],
    pub head_u: [f32; 4],
    pub fur: [f32; 4],
    pub fur2: [f32; 4],
    pub eye: [f32; 4],
    pub pupil: [f32; 4],
    pub outline: [f32; 4],
    pub line_c: [f32; 4],
    pub inner: [f32; 4],
    pub acc: [f32; 4],
    pub p1: [f32; 4],
    pub p2: [f32; 4],
    pub p3: [f32; 4],
    pub quad: [f32; 4],
    pub screen: [f32; 4],
}

#[derive(Clone, Copy, Debug)]
#[repr(i32)]
pub enum Part {
    Body = 0,
    Neck = 1,
    Head = 2,
    Foreleg = 3,
    Forelow = 4,
    Hindleg = 5,
    Hindlow = 6,
    Paw = 7,
    Ear = 8,
    Tail = 9,
    Acc = 10,
    White = 11,
    Muzzle = 12,
}

impl Part {
    pub fn raw(self) -> f32 {
        self as i32 as f32
    }
}

pub struct RigFrame {
    pub prims: Vec<Prim>,
    pub u: Uniforms,
    pub head: V2,
    #[allow(dead_code)]
    pub ear_top: V2,
    pub paw: V2,
}

pub fn project_ground(x: f32, y: f32) -> V2 {
    V2::new(x, y * CAM_S)
}

pub fn build_rig(
    pose: &Pose,
    s: &Style,
    heading: f32,
    eyes: EyeMode,
    spinner: f32,
    time: f32,
    shadow: f32,
    wind: f32,
) -> RigFrame {
    let mut prims = Vec::with_capacity(80);
    let ch = heading.cos();
    let sh = heading.sin();
    let cx = pose.roll_x.cos();
    let sx = pose.roll_x.sin();
    let cy = pose.roll_y.cos();
    let sy = pose.roll_y.sin();
    let pivot = 23.0;
    let rolling = pose.roll_x.abs() > 0.01 || pose.roll_y.abs() > 0.01;

    let rot = |v: V3| -> V3 {
        if !rolling {
            return v;
        }
        let a = V3::new(v.x * cy + v.z * sy, v.y, -v.x * sy + v.z * cy);
        V3::new(a.x, a.y * cx - a.z * sx, a.y * sx + a.z * cx)
    };
    let world = |p: V3| -> V3 {
        let mut q = p;
        q.z -= pivot;
        q = rot(q);
        q.z += pivot;
        q.x *= 1.0 - pose.squash * 0.5;
        q.y *= 1.0 - pose.squash * 0.5;
        q.z = q.z * (1.0 + pose.squash) + pose.lift;
        V3::new(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z)
    };
    let view_dir = |d: V3| -> V3 {
        let q = rot(d);
        let w = V3::new(q.x * ch - q.y * sh, q.x * sh + q.y * ch, q.z);
        V3::new(w.x, w.y * CAM_S + w.z * CAM_C, -w.y * CAM_C + w.z * CAM_S)
    };
    let proj = |w: V3| -> V3 {
        V3::new(
            w.x + ORIGIN_U.x,
            w.y * CAM_S + w.z * CAM_C + ORIGIN_U.y,
            -w.y * CAM_C + w.z * CAM_S,
        )
    };
    let ground = |w: V3| -> V2 {
        V2::new(
            w.x + w.z * 0.24 + ORIGIN_U.x,
            (w.y - w.z * 0.02) * CAM_S + ORIGIN_U.y - 1.0,
        )
    };
    let flat = |p: V3| -> V2 {
        let q = proj(world(p));
        V2::new(q.x, q.y)
    };

    let mut add = |a: V3,
                   ra: f32,
                   b: V3,
                   rb: f32,
                   part: Part,
                   k: f32,
                   up: V3,
                   t0: f32,
                   t1: f32,
                   side: f32| {
        if prims.len() >= 100 {
            return;
        }
        let wa = world(a);
        let wb = world(b);
        let pa = proj(wa);
        let pb = proj(wb);
        let ga = ground(wa);
        let gb = ground(wb);
        let u = view_dir(up);
        prims.push(Prim {
            a: [pa.x, pa.y, pa.z, ra],
            b: [pb.x, pb.y, pb.z, rb],
            sh: [ga.x, ga.y, gb.x, gb.y],
            up: [u.x, u.y, u.z, k],
            info: [part.raw(), t0, t1, side],
        });
    };

    let up_z = V3::new(0.0, 0.0, 1.0);

    // Torso
    let axis = (pose.chest - pose.hip).norm();
    let dorsal = (V3::new(-axis.z, 0.0, axis.x) + V3::new(0.0, 0.0, 0.001)).norm();
    let hr = pose.hip_r * s.chub;
    let cr = pose.chest_r * s.chub;
    add(pose.hip, hr, pose.chest, cr, Part::Body, 0.0, dorsal, 0.0, 1.0, 0.0);

    // Head frame
    let cyaw = pose.head_yaw.cos();
    let syaw = pose.head_yaw.sin();
    let cp = pose.head_pitch.cos();
    let sp = pose.head_pitch.sin();
    let cr2 = pose.head_roll.cos();
    let sr = pose.head_roll.sin();
    let f_vec = V3::new(cyaw * cp, syaw * cp, sp);
    let l0 = V3::new(-syaw, cyaw, 0.0);
    let u0 = f_vec.cross(l0);
    let l_vec = l0 * cr2 + u0 * sr;
    let u_vec = u0 * cr2 - l0 * sr;
    let hs = s.head * 1.1;
    let head_pt = |f: f32, l: f32, u: f32| -> V3 { pose.head + (f_vec * f + l_vec * l + u_vec * u) * hs };

    let neck_end = pose.chest.mix(pose.head, 0.6);
    add(pose.chest, cr * 0.92, neck_end, 13.0 * hs, Part::Neck, 9.0, dorsal, 0.0, 1.0, 0.0);
    let r_head = 19.0 * hs;
    add(head_pt(-1.5, 0.0, 2.0), 18.0 * hs, head_pt(3.0, 0.0, -3.0), 16.0 * hs, Part::Head, 8.0, u_vec, 0.0, 1.0, 0.0);
    if s.animal == Animal::Fox || s.animal == Animal::Dog {
        let len = if s.animal == Animal::Fox { 23.0 } else { 19.0 };
        let rad = if s.animal == Animal::Fox { 3.2 } else { 7.0 };
        add(head_pt(8.0, 0.0, -6.0), 10.0 * hs, head_pt(len, 0.0, -7.0), rad * hs, Part::Muzzle, 5.0, u_vec, 0.0, 1.0, 0.0);
    }
    if s.animal == Animal::Bear {
        add(head_pt(8.0, 0.0, -6.0), 9.0 * hs, head_pt(15.0, 0.0, -6.0), 7.0 * hs, Part::Muzzle, 3.0, u_vec, 0.0, 1.0, 0.0);
    }

    // Ears
    let e = s.ears;
    let back = pose.ear_back;
    for side in [1.0_f32, -1.0_f32] {
        match s.animal {
            Animal::Bunny => {
                let flop = 0.12 + back * 0.7;
                let mid = head_pt(-3.0 - 18.0 * flop, side * 9.0, 12.0 + 22.0 * e);
                let tip = head_pt(-4.0 - 46.0 * flop, side * (11.0 + 6.0 * flop), 10.0 + 46.0 * e * (1.0 - flop * 0.5));
                add(head_pt(-1.0, side * 7.0, 11.0), 6.0, mid, 7.2, Part::Ear, 5.0, f_vec, 0.0, 0.5, side);
                add(mid, 7.2, tip, 3.6, Part::Ear, 3.0, f_vec, 0.5, 1.0, side);
            }
            Animal::Bear => {
                add(head_pt(-2.0, side * 12.0, 12.0), 7.0 * e, head_pt(-3.0 - 4.0 * back, side * 14.0, 17.0), 7.0 * e, Part::Ear, 2.0, f_vec, 0.0, 1.0, side);
            }
            Animal::Dog => {
                let mid = head_pt(-3.0 - 6.0 * back, side * 20.0, 6.0);
                let tip = head_pt(-2.0 - 12.0 * back, side * 21.0, 6.0 - 15.0 * e);
                add(head_pt(-2.0, side * 13.0, 12.0), 6.0, mid, 7.5 * e, Part::Ear, 3.0, f_vec, 0.0, 0.5, side);
                add(mid, 7.5 * e, tip, 6.0 * e, Part::Ear, 2.0, f_vec, 0.5, 1.0, side);
            }
            _ => {
                let tall = (24.0 - 6.0 * back) * e * (1.0 - pose.tuck * 0.55);
                let mid = head_pt(-2.5 - 4.0 * back, side * (11.0 + 2.0 * back), 9.0 + tall * 0.5);
                let tip = head_pt(-4.0 - 11.0 * back, side * (13.0 + 6.0 * back), 9.0 + tall);
                add(head_pt(-2.0, side * 9.0, 7.0), 10.5, mid, 6.9, Part::Ear, 6.0, f_vec, 0.0, 0.5, side);
                add(mid, 6.9, tip, 1.5 + pose.tuck * 3.0, Part::Ear, 5.0, f_vec, 0.5, 1.0, side);
            }
        }
    }

    // Legs
    let mut leg = |root: V3, paw: V3, front: bool| {
        let bend = if front { -2.0 } else { 4.0 };
        let knee = root.mix(paw, 0.52) + V3::new(bend, 0.0, 0.0);
        let foot = paw + V3::new(3.2, 0.0, 0.0);
        add(root, if front { 8.0 } else { 9.4 }, knee, 6.7, if front { Part::Foreleg } else { Part::Hindleg }, 6.0, up_z, 0.0, 0.5, 0.0);
        add(knee, 6.7, paw, 6.0, if front { Part::Forelow } else { Part::Hindlow }, 4.0, up_z, 0.5, 1.0, 0.0);
        add(paw, 6.2, foot, 6.0, Part::Paw, 2.0, up_z, 0.0, 1.0, 0.0);
    };
    leg(pose.chest + V3::new(0.0, 6.0, -3.0), pose.fl, true);
    leg(pose.chest + V3::new(0.0, -6.0, -3.0), pose.fr, true);
    leg(pose.hip + V3::new(-1.0, 7.0, -3.0), pose.hl, false);
    leg(pose.hip + V3::new(-1.0, -7.0, -3.0), pose.hr, false);

    // Tail
    let mut tp = pose.hip + pose.tail_base;
    let mut el = pose.tail_up;
    let mut sd = pose.tail_side;
    let short = s.animal == Animal::Bunny || s.animal == Animal::Bear;
    if short {
        let n = pose.hip + V3::new(-hr * 0.95, 0.0, 4.0);
        add(n, 7.0 * s.tail, n + V3::new(-1.0, 0.0, 1.0), 7.0 * s.tail, if s.animal == Animal::Bunny { Part::White } else { Part::Tail }, 1.0, up_z, 0.0, 1.0, 0.0);
    } else {
        let n = 18;
        let seg = 60.0 * s.tail * (1.0 - pose.tuck * 0.55) / n as f32;
        let rad = |t: f32| -> f32 {
            let thin = 5.2 - 2.2 * t;
            thin + (s.fluff - 1.0) * 4.2 * (PI * (0.12 + t * 0.86).min(1.0)).sin() + if t == 0.0 { 0.8 } else { 0.0 }
        };
        for i in 0..n {
            let dir = V3::new(-el.cos() * sd.cos(), el.cos() * sd.sin(), el.sin());
            let mut q = tp + dir * seg;
            if !rolling {
                q.z = q.z.max(4.5);
            }
            let t0 = i as f32 / n as f32;
            let t1 = (i + 1) as f32 / n as f32;
            add(tp, rad(t0), q, rad(t1), Part::Tail, if i == 0 { 7.0 } else { 1.5 }, V3::new(-1.0, 0.0, 0.0), t0, t1, 0.0);
            tp = q;
            let u = i as f32 / (n - 1) as f32;
            let share = 7.0 / n as f32 * (0.55 + 0.9 * u);
            el += pose.tail_curl * 1.16 * share;
            sd += (pose.tail_side_curl + pose.tail_wave * (time * 3.2 - u * 3.4).sin()) * share;
        }
    }

    // Accessories
    match s.accessory {
        Accessory::None => {}
        Accessory::Collar | Accessory::Bow => {
            let n = pose.chest.mix(pose.head, 0.42);
            let f = (pose.head - pose.chest).norm();
            let fw = (V3::new(f.z, 0.0, -f.x) + V3::new(0.001, 0.0, 0.0)).norm();
            let r = 12.6 * s.chub.max(hs);
            let mut prev = n + fw * r * 0.9;
            for i in 1..=10 {
                let a = i as f32 / 10.0 * 2.0 * PI;
                let q = n + (fw * a.cos() * 0.9 + V3::new(0.0, 1.0, 0.0) * a.sin()) * r;
                add(prev, 2.6, q, 2.6, Part::Acc, 0.0, up_z, 0.0, 1.0, 0.0);
                prev = q;
            }
            let c = n + fw * (r + 2.5) - f;
            if s.accessory == Accessory::Collar {
                add(c - f * 2.5, 4.0, c - f * 3.0, 4.0, Part::White, 0.0, up_z, 0.0, 1.0, 0.0);
            } else {
                for y in [1.0_f32, -1.0_f32] {
                    add(c + V3::new(0.0, y, 0.0), 1.6, c + V3::new(0.0, y * 8.5, 0.0) + f * 0.5, 5.0, Part::Acc, 0.0, up_z, 0.0, 1.0, 0.0);
                }
                add(c + fw * 2.0, 2.6, c + fw * 2.0, 2.5, Part::White, 0.0, up_z, 0.0, 1.0, 0.0);
            }
        }
        Accessory::Cape => {
            let back_dir = (pose.hip - pose.chest).norm();
            let n = pose.chest.mix(pose.head, 0.3);
            for y in [0.0_f32, -1.0_f32, 1.0_f32] {
                let flap = (time * (4.0 + 13.0 * wind) + y * 1.3).sin() * (0.6 + 4.4 * wind);
                let a = n + V3::new(-3.0, y * 7.0, 3.0);
                let b = pose.chest.mix(pose.hip, 0.55) + dorsal * (hr + 1.5 + 5.0 * wind) + V3::new(0.0, y * 9.0, flap * 0.4);
                let mut c = pose.hip + dorsal * (hr + 0.5 + 9.0 * wind) + back_dir * (6.0 + 10.0 * wind) + V3::new(0.0, y * 12.0, flap);
                let mut d = c + V3::new(-5.0, y * 2.0, -14.0).mix(V3::new(-19.0, y * 3.0, 3.0 - flap * 1.7), wind);
                if !rolling {
                    c.z = c.z.max(7.0);
                    d.z = d.z.max(5.0);
                }
                add(a, 5.0, b, 5.5, Part::Acc, 3.0, up_z, 0.0, 1.0, 0.0);
                add(b, 5.5, c, 6.0, Part::Acc, 3.0, up_z, 0.0, 1.0, 0.0);
                add(c, 6.0, d, 5.0, Part::Acc, 3.0, up_z, 0.0, 1.0, 0.0);
            }
            let f = (pose.head - pose.chest).norm();
            let fw = (V3::new(f.z, 0.0, -f.x) + V3::new(0.001, 0.0, 0.0)).norm();
            let r = 12.4 * s.chub.max(hs);
            let o = pose.chest.mix(pose.head, 0.4);
            let mut prev = o + fw * r * 0.9;
            for i in 1..=10 {
                let g = i as f32 / 10.0 * 2.0 * PI;
                let q = o + (fw * g.cos() * 0.9 + V3::new(0.0, 1.0, 0.0) * g.sin()) * r;
                add(prev, 2.8, q, 2.8, Part::Acc, 0.0, up_z, 0.0, 1.0, 0.0);
                prev = q;
            }
        }
        Accessory::Santa => {
            let tilt = (time * 2.0).sin() * 2.0;
            let mut prev = head_pt(1.0, 12.5, 14.5);
            for i in 1..=10 {
                let a = i as f32 / 10.0 * 2.0 * PI;
                let q = head_pt(1.0 - 10.0 * a.sin(), 12.5 * a.cos(), 14.5);
                add(prev, 3.6, q, 3.6, Part::White, 0.0, up_z, 0.0, 1.0, 0.0);
                prev = q;
            }
            add(head_pt(0.0, 0.0, 17.0), 11.5, head_pt(-5.0, 4.0, 33.0), 5.5, Part::Acc, 0.0, up_z, 0.0, 1.0, 0.0);
            add(head_pt(-5.0, 4.0, 33.0), 5.5, head_pt(-12.0, 14.0 + tilt, 34.0), 2.6, Part::Acc, 1.0, up_z, 0.0, 1.0, 0.0);
            add(head_pt(-13.0, 18.0 + tilt, 30.0), 4.8, head_pt(-13.0, 18.0 + tilt, 30.1), 4.8, Part::White, 0.0, up_z, 0.0, 1.0, 0.0);
        }
    }

    let hc = proj(world(head_pt(1.2, 0.0, 0.0)));
    let fur_c = hex_rgba(&s.fur);
    let lum = fur_c[0] * 0.3 + fur_c[1] * 0.59 + fur_c[2] * 0.11;
    let line_c = if lum < 0.25 {
        [
            fur_c[0] + (1.0 - fur_c[0]) * 0.26,
            fur_c[1] + (1.0 - fur_c[1]) * 0.26,
            fur_c[2] + (1.0 - fur_c[2]) * 0.26,
            1.0,
        ]
    } else {
        [fur_c[0] * 0.72, fur_c[1] * 0.72, fur_c[2] * 0.72, 1.0]
    };
    let vf = view_dir(f_vec);
    let vl = view_dir(l_vec);
    let vu = view_dir(u_vec);

    let u = Uniforms {
        view: [1.0, CANVAS_H, prims.len() as f32, time],
        head_c: [hc.x, hc.y, hc.z, r_head],
        head_f: [vf.x, vf.y, vf.z, 0.0],
        head_l: [vl.x, vl.y, vl.z, 0.0],
        head_u: [vu.x, vu.y, vu.z, 0.0],
        fur: fur_c,
        fur2: hex_rgba(&s.fur2),
        eye: hex_rgba(&s.eye),
        pupil: hex_rgba(&s.pupil),
        outline: hex_rgba(&s.outline),
        line_c,
        inner: hex_rgba(&s.inner),
        acc: hex_rgba(&s.accessory_color),
        p1: [s.pattern.raw() as f32, 3.4 * s.outline_width, eyes.raw(), pose.eye_open],
        p2: [pose.mouth, spinner, if s.nose { 1.0 } else { 0.0 }, s.eye_size],
        p3: [0.17 * shadow, s.pupil_size, s.animal.index() as f32, 0.0],
        quad: [0.0, 0.0, CANVAS_W, CANVAS_H],
        screen: [CANVAS_W, CANVAS_H, 1.0, 0.0],
    };

    let e1 = flat(head_pt(-4.0, 13.0, 38.0));
    let e2 = flat(head_pt(-4.0, -13.0, 38.0));
    let lead = clamp01((pose.fr.x - pose.fl.x) / 12.0 + 0.5);
    let paw_pos = flat(pose.fl.mix(pose.fr, lead) + V3::new(5.0, 0.0, -4.0));

    RigFrame {
        prims,
        u,
        head: V2::new(hc.x, hc.y),
        ear_top: V2::new(hc.x, e1.y.max(e2.y)),
        paw: paw_pos,
    }
}
