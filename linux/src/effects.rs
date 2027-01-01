use bytemuck::{Pod, Zeroable};
use rand::Rng;
use std::f32::consts::PI;
use crate::follower::Follower;
use crate::math::{hex_rgba, V2};
use crate::model::Look;
use crate::pose::Act;
use crate::rig::{RigFrame, CAM_C, CAM_S};
use crate::style::{Power, Style};
use crate::toys::Plaything;

#[derive(Clone, Copy, Debug, Default, Pod, Zeroable)]
#[repr(C)]
pub struct FxVertex {
    pub pos: [f32; 2],   // screen pixels, origin top-left
    pub color: [f32; 4], // straight RGBA
}

#[derive(Default)]
pub struct FxBuilder {
    pub verts: Vec<FxVertex>,
}

impl FxBuilder {
    pub fn clear(&mut self) {
        self.verts.clear();
    }

    pub fn tri(&mut self, a: V2, b: V2, c: V2, color: [f32; 4]) {
        self.verts.push(FxVertex { pos: [a.x, a.y], color });
        self.verts.push(FxVertex { pos: [b.x, b.y], color });
        self.verts.push(FxVertex { pos: [c.x, c.y], color });
    }

    pub fn circle(&mut self, c: V2, r: f32, segs: usize, color: [f32; 4]) {
        for i in 0..segs {
            let a0 = i as f32 / segs as f32 * 2.0 * PI;
            let a1 = (i + 1) as f32 / segs as f32 * 2.0 * PI;
            self.tri(
                c,
                V2::new(c.x + a0.cos() * r, c.y + a0.sin() * r),
                V2::new(c.x + a1.cos() * r, c.y + a1.sin() * r),
                color,
            );
        }
    }

    pub fn ellipse(&mut self, c: V2, rx: f32, ry: f32, segs: usize, color: [f32; 4]) {
        for i in 0..segs {
            let a0 = i as f32 / segs as f32 * 2.0 * PI;
            let a1 = (i + 1) as f32 / segs as f32 * 2.0 * PI;
            self.tri(
                c,
                V2::new(c.x + a0.cos() * rx, c.y + a0.sin() * ry),
                V2::new(c.x + a1.cos() * rx, c.y + a1.sin() * ry),
                color,
            );
        }
    }

    pub fn ring(&mut self, c: V2, rx: f32, ry: f32, thickness: f32, segs: usize, color: [f32; 4]) {
        let irx = (rx - thickness).max(0.0);
        let iry = (ry - thickness).max(0.0);
        for i in 0..segs {
            let a0 = i as f32 / segs as f32 * 2.0 * PI;
            let a1 = (i + 1) as f32 / segs as f32 * 2.0 * PI;
            let o0 = V2::new(c.x + a0.cos() * rx, c.y + a0.sin() * ry);
            let o1 = V2::new(c.x + a1.cos() * rx, c.y + a1.sin() * ry);
            let i0 = V2::new(c.x + a0.cos() * irx, c.y + a0.sin() * iry);
            let i1 = V2::new(c.x + a1.cos() * irx, c.y + a1.sin() * iry);
            self.tri(o0, o1, i1, color);
            self.tri(o0, i1, i0, color);
        }
    }

    pub fn line(&mut self, a: V2, b: V2, w: f32, color: [f32; 4]) {
        let d = b - a;
        let l = d.len();
        if l < 1e-4 {
            return;
        }
        let n = V2::new(-d.y / l, d.x / l) * (w * 0.5);
        let p0 = a + n;
        let p1 = a - n;
        let p2 = b - n;
        let p3 = b + n;
        self.tri(p0, p1, p2, color);
        self.tri(p0, p2, p3, color);
    }

    pub fn star(&mut self, c: V2, r_out: f32, r_in: f32, points: usize, rot: f32, color: [f32; 4]) {
        let total = points * 2;
        for i in 0..total {
            let a0 = rot + i as f32 / total as f32 * 2.0 * PI;
            let a1 = rot + (i + 1) as f32 / total as f32 * 2.0 * PI;
            let r0 = if i % 2 == 0 { r_out } else { r_in };
            let r1 = if (i + 1) % 2 == 0 { r_out } else { r_in };
            self.tri(
                c,
                V2::new(c.x + a0.cos() * r0, c.y + a0.sin() * r0),
                V2::new(c.x + a1.cos() * r1, c.y + a1.sin() * r1),
                color,
            );
        }
    }

    pub fn heart(&mut self, c: V2, s: f32, color: [f32; 4]) {
        // Simple cute heart from 2 circles + triangle
        self.circle(V2::new(c.x - s * 0.45, c.y - s * 0.2), s * 0.5, 10, color);
        self.circle(V2::new(c.x + s * 0.45, c.y - s * 0.2), s * 0.5, 10, color);
        self.tri(
            V2::new(c.x - s * 0.9, c.y - s * 0.05),
            V2::new(c.x + s * 0.9, c.y - s * 0.05),
            V2::new(c.x, c.y + s * 1.05),
            color,
        );
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum SparkKind {
    Flame,
    Flake,
    Star,
    Ring,
    Smoke,
    Rock,
    Bolt,
}

struct Spark {
    kind: SparkKind,
    p: V2, // screen px, origin top-left
    v: V2,
    life: f32,
    max_life: f32,
    size: f32,
    grow: f32,
    rot: f32,
    spin: f32,
    color: [f32; 4],
    floor_y: f32,
    fall: f32,
}

pub struct PowerSystem {
    sparks: Vec<Spark>,
    idle_timer: f32,
    trail_owed: f32,
    last_pos: Option<V2>,
    bolt_pts: Vec<(V2, f32)>, // (screen px top-left, age)
}

impl Default for PowerSystem {
    fn default() -> Self {
        Self {
            sparks: Vec::new(),
            idle_timer: 0.6,
            trail_owed: 0.0,
            last_pos: None,
            bolt_pts: Vec::new(),
        }
    }
}

impl PowerSystem {
    pub fn step(
        &mut self,
        dt: f32,
        style: &Style,
        follower: &Follower,
        rig: &RigFrame,
        k: f32,
        screen_h: f32,
        alpha: f32,
    ) {
        let power = style.power();
        let main = hex_rgba(&style.accent);
        let second = hex_rgba(&style.accessory_color);
        let feet_screen = V2::new(follower.pos.x, screen_h - follower.pos.y);
        let body_screen = V2::new(feet_screen.x, feet_screen.y - 30.0 * k);
        let paw_screen = V2::new(
            follower.pos.x + (rig.paw.x - 120.0) * k,
            screen_h - (follower.pos.y + (rig.paw.y - 58.0) * k),
        );

        let mut rng = rand::thread_rng();

        if power != Power::None {
            let last = self.last_pos.unwrap_or(feet_screen);
            let moved = (feet_screen - last).len();
            self.last_pos = Some(feet_screen);
            let fast = follower.anim.act == Act::Run
                || (matches!(follower.anim.act, Act::Drag | Act::Walk) && moved / dt.max(0.001) > 170.0 * k);

            if fast {
                if power == Power::Lightning {
                    self.bolt_pts.push((body_screen, 0.0));
                } else {
                    self.trail_owed += moved / k.max(0.2);
                    let spacing = match power {
                        Power::Fire => 3.5,
                        Power::Shadow => 5.0,
                        _ => 7.0,
                    };
                    while self.trail_owed >= spacing {
                        self.trail_owed -= spacing;
                        self.spawn_trail(power, body_screen, feet_screen, k, main, second, &mut rng);
                    }
                }
            }

            if let Some(cue) = follower.cue {
                match cue {
                    Act::LeftPaw | Act::RightPaw | Act::BothPaws => {
                        let big = if cue == Act::BothPaws { 1.5 } else { 1.0 };
                        self.burst(power, paw_screen, feet_screen.y, k, big, main, second, &mut rng);
                    }
                    Act::Meow | Act::Fall => {
                        self.burst(power, body_screen, feet_screen.y, k, 1.3, main, second, &mut rng);
                    }
                    _ => {}
                }
            }

            if matches!(follower.anim.act, Act::Idle | Act::Sit) && power != Power::Quake {
                self.idle_timer -= dt;
                if self.idle_timer <= 0.0 {
                    self.idle_timer = rng.gen_range(0.35..1.1);
                    self.spawn_idle(power, body_screen, feet_screen, k, main, second, &mut rng);
                }
            }
        }

        for (_, age) in &mut self.bolt_pts {
            *age += dt;
        }
        self.bolt_pts.retain(|(_, age)| *age < 0.34);

        for sp in &mut self.sparks {
            sp.life += dt;
            sp.v.y += sp.fall * dt;
            sp.p = sp.p + sp.v * dt;
            if sp.kind == SparkKind::Rock && sp.p.y > sp.floor_y {
                sp.p.y = sp.floor_y;
                sp.v.y = -sp.v.y.abs() * 0.35;
                sp.v.x *= 0.8;
            }
            sp.size = (sp.size + sp.grow * dt).max(0.5);
            sp.rot += sp.spin * dt;
        }
        self.sparks.retain(|s| s.life < s.max_life);
        if self.sparks.len() > 260 {
            let excess = self.sparks.len() - 260;
            self.sparks.drain(0..excess);
        }
        let _ = alpha;
    }

    fn spawn_trail(
        &mut self,
        power: Power,
        body: V2,
        feet: V2,
        k: f32,
        main: [f32; 4],
        second: [f32; 4],
        rng: &mut impl Rng,
    ) {
        let jx = rng.gen_range(-18.0..18.0) * k;
        let jy = rng.gen_range(-14.0..14.0) * k;
        match power {
            Power::Fire => {
                let c = if rng.gen_bool(0.6) { main } else { second };
                self.sparks.push(Spark {
                    kind: SparkKind::Flame,
                    p: V2::new(body.x + jx, body.y + jy),
                    v: V2::new(rng.gen_range(-25.0..25.0), rng.gen_range(-110.0..-45.0)),
                    life: 0.0,
                    max_life: rng.gen_range(0.25..0.5),
                    size: rng.gen_range(7.0..13.0) * k,
                    grow: -16.0 * k,
                    rot: 0.0,
                    spin: 0.0,
                    color: c,
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Ice => {
                if rng.gen_bool(0.55) {
                    self.sparks.push(Spark {
                        kind: SparkKind::Flake,
                        p: V2::new(body.x + jx, body.y + jy),
                        v: V2::new(rng.gen_range(-20.0..20.0), rng.gen_range(10.0..40.0)),
                        life: 0.0,
                        max_life: rng.gen_range(0.45..0.85),
                        size: rng.gen_range(5.0..9.0) * k,
                        grow: -4.0 * k,
                        rot: rng.gen_range(0.0..PI),
                        spin: rng.gen_range(-3.0..3.0),
                        color: main,
                        floor_y: feet.y,
                        fall: 20.0,
                    });
                } else {
                    self.sparks.push(Spark {
                        kind: SparkKind::Smoke,
                        p: V2::new(feet.x + jx, feet.y),
                        v: V2::new(rng.gen_range(-18.0..18.0), rng.gen_range(-18.0..4.0)),
                        life: 0.0,
                        max_life: 0.55,
                        size: 9.0 * k,
                        grow: 14.0 * k,
                        rot: 0.0,
                        spin: 0.0,
                        color: hex_rgba("EAF8FF"),
                        floor_y: feet.y,
                        fall: 0.0,
                    });
                }
            }
            Power::Quake => {
                if rng.gen_bool(0.35) {
                    self.sparks.push(Spark {
                        kind: SparkKind::Rock,
                        p: V2::new(feet.x + jx, feet.y - 2.0),
                        v: V2::new(rng.gen_range(-90.0..90.0), rng.gen_range(-220.0..-90.0)),
                        life: 0.0,
                        max_life: 0.7,
                        size: rng.gen_range(4.0..8.0) * k,
                        grow: 0.0,
                        rot: rng.gen_range(0.0..PI),
                        spin: rng.gen_range(-6.0..6.0),
                        color: hex_rgba("8B7B6B"),
                        floor_y: feet.y,
                        fall: 620.0,
                    });
                } else {
                    self.sparks.push(Spark {
                        kind: SparkKind::Smoke,
                        p: V2::new(feet.x + jx, feet.y),
                        v: V2::new(rng.gen_range(-25.0..25.0), rng.gen_range(-25.0..-5.0)),
                        life: 0.0,
                        max_life: 0.45,
                        size: 8.0 * k,
                        grow: 14.0 * k,
                        rot: 0.0,
                        spin: 0.0,
                        color: hex_rgba("CBB79C"),
                        floor_y: feet.y,
                        fall: 0.0,
                    });
                }
            }
            Power::Shadow => {
                let c = if rng.gen_bool(0.7) { second } else { main };
                self.sparks.push(Spark {
                    kind: SparkKind::Smoke,
                    p: V2::new(body.x + jx, body.y + jy),
                    v: V2::new(rng.gen_range(-18.0..18.0), rng.gen_range(-30.0..6.0)),
                    life: 0.0,
                    max_life: 0.6,
                    size: rng.gen_range(10.0..16.0) * k,
                    grow: 14.0 * k,
                    rot: 0.0,
                    spin: 0.0,
                    color: [c[0], c[1], c[2], 0.55],
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Stars => {
                let c = if rng.gen_bool(0.5) { main } else { second };
                self.sparks.push(Spark {
                    kind: SparkKind::Star,
                    p: V2::new(body.x + jx, body.y + jy),
                    v: V2::new(rng.gen_range(-25.0..25.0), rng.gen_range(-35.0..15.0)),
                    life: 0.0,
                    max_life: 0.55,
                    size: rng.gen_range(6.0..11.0) * k,
                    grow: -8.0 * k,
                    rot: rng.gen_range(0.0..PI),
                    spin: rng.gen_range(-4.0..4.0),
                    color: c,
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            _ => {}
        }
    }

    #[allow(clippy::too_many_arguments)]
    fn burst(
        &mut self,
        power: Power,
        at: V2,
        floor_y: f32,
        k: f32,
        big: f32,
        main: [f32; 4],
        second: [f32; 4],
        rng: &mut impl Rng,
    ) {
        match power {
            Power::Lightning => {
                self.sparks.push(Spark {
                    kind: SparkKind::Ring,
                    p: V2::new(at.x, floor_y),
                    v: V2::default(),
                    life: 0.0,
                    max_life: 0.35,
                    size: 10.0 * k,
                    grow: 180.0 * k * big,
                    rot: 0.0,
                    spin: 0.0,
                    color: main,
                    floor_y,
                    fall: 0.0,
                });
                let n = (7.0 * big) as usize;
                for i in 0..n {
                    let a = i as f32 / n as f32 * 2.0 * PI + rng.gen_range(-0.2..0.2);
                    self.sparks.push(Spark {
                        kind: SparkKind::Bolt,
                        p: at,
                        v: V2::new(a.cos() * 160.0 * k, a.sin() * 160.0 * k),
                        life: 0.0,
                        max_life: 0.22,
                        size: 26.0 * k * big,
                        grow: 0.0,
                        rot: a,
                        spin: 0.0,
                        color: main,
                        floor_y,
                        fall: 0.0,
                    });
                }
            }
            Power::Fire => {
                for _ in 0..(14.0 * big) as usize {
                    let a = rng.gen_range(0.0..2.0 * PI);
                    let sp = rng.gen_range(50.0..150.0) * k;
                    self.sparks.push(Spark {
                        kind: SparkKind::Flame,
                        p: at,
                        v: V2::new(a.cos() * sp, a.sin() * sp - 70.0),
                        life: 0.0,
                        max_life: rng.gen_range(0.28..0.5),
                        size: rng.gen_range(8.0..14.0) * k,
                        grow: -18.0 * k,
                        rot: 0.0,
                        spin: 0.0,
                        color: if rng.gen_bool(0.5) { main } else { second },
                        floor_y,
                        fall: 0.0,
                    });
                }
            }
            Power::Ice => {
                for _ in 0..(8.0 * big) as usize {
                    let a = rng.gen_range(0.0..2.0 * PI);
                    let sp = rng.gen_range(60.0..140.0) * k;
                    self.sparks.push(Spark {
                        kind: SparkKind::Flake,
                        p: at,
                        v: V2::new(a.cos() * sp, a.sin() * sp),
                        life: 0.0,
                        max_life: 0.5,
                        size: rng.gen_range(6.0..10.0) * k,
                        grow: -6.0 * k,
                        rot: a,
                        spin: rng.gen_range(-5.0..5.0),
                        color: main,
                        floor_y,
                        fall: 40.0,
                    });
                }
            }
            Power::Quake => {
                for r in 0..2 {
                    self.sparks.push(Spark {
                        kind: SparkKind::Ring,
                        p: V2::new(at.x, floor_y),
                        v: V2::default(),
                        life: 0.0,
                        max_life: 0.4 + r as f32 * 0.15,
                        size: (14.0 + r as f32 * 10.0) * k,
                        grow: (180.0 + r as f32 * 40.0) * k * big,
                        rot: 0.0,
                        spin: 0.0,
                        color: hex_rgba("CBB79C"),
                        floor_y,
                        fall: 0.0,
                    });
                }
                for _ in 0..(9.0 * big) as usize {
                    self.sparks.push(Spark {
                        kind: SparkKind::Rock,
                        p: V2::new(at.x, floor_y - 2.0),
                        v: V2::new(rng.gen_range(-170.0..170.0) * k, rng.gen_range(-280.0..-120.0) * k),
                        life: 0.0,
                        max_life: 0.75,
                        size: rng.gen_range(4.0..8.0) * k,
                        grow: 0.0,
                        rot: rng.gen_range(0.0..PI),
                        spin: rng.gen_range(-8.0..8.0),
                        color: hex_rgba("8B7B6B"),
                        floor_y,
                        fall: 620.0,
                    });
                }
            }
            Power::Shadow => {
                for i in 0..(12.0 * big) as usize {
                    let a = i as f32 / (12.0 * big) * 2.0 * PI;
                    let sp = rng.gen_range(40.0..100.0) * k;
                    let c = if i % 3 == 0 { main } else { second };
                    self.sparks.push(Spark {
                        kind: SparkKind::Smoke,
                        p: at,
                        v: V2::new(a.cos() * sp, a.sin() * sp * 0.6 - 15.0),
                        life: 0.0,
                        max_life: 0.6,
                        size: rng.gen_range(12.0..18.0) * k,
                        grow: 16.0 * k,
                        rot: 0.0,
                        spin: 0.0,
                        color: [c[0], c[1], c[2], 0.55],
                        floor_y,
                        fall: 0.0,
                    });
                }
            }
            Power::Stars => {
                for i in 0..(12.0 * big) as usize {
                    let a = i as f32 / (12.0 * big) * 2.0 * PI;
                    let sp = rng.gen_range(50.0..140.0) * k;
                    let c = if i % 2 == 0 { main } else { second };
                    self.sparks.push(Spark {
                        kind: SparkKind::Star,
                        p: at,
                        v: V2::new(a.cos() * sp, a.sin() * sp),
                        life: 0.0,
                        max_life: 0.55,
                        size: rng.gen_range(7.0..12.0) * k,
                        grow: -9.0 * k,
                        rot: a,
                        spin: rng.gen_range(-6.0..6.0),
                        color: c,
                        floor_y,
                        fall: 0.0,
                    });
                }
            }
            Power::None => {}
        }
    }

    fn spawn_idle(
        &mut self,
        power: Power,
        body: V2,
        feet: V2,
        k: f32,
        main: [f32; 4],
        second: [f32; 4],
        rng: &mut impl Rng,
    ) {
        let off = V2::new(rng.gen_range(-24.0..24.0) * k, rng.gen_range(-20.0..10.0) * k);
        match power {
            Power::Lightning => {
                let a = rng.gen_range(0.0..2.0 * PI);
                self.sparks.push(Spark {
                    kind: SparkKind::Bolt,
                    p: body + off,
                    v: V2::default(),
                    life: 0.0,
                    max_life: 0.16,
                    size: 16.0 * k,
                    grow: 0.0,
                    rot: a,
                    spin: 0.0,
                    color: main,
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Fire => {
                self.sparks.push(Spark {
                    kind: SparkKind::Flame,
                    p: body + off,
                    v: V2::new(rng.gen_range(-10.0..10.0), -45.0),
                    life: 0.0,
                    max_life: 0.45,
                    size: 7.0 * k,
                    grow: -10.0 * k,
                    rot: 0.0,
                    spin: 0.0,
                    color: if rng.gen_bool(0.5) { main } else { second },
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Ice => {
                self.sparks.push(Spark {
                    kind: SparkKind::Flake,
                    p: V2::new(body.x + off.x, body.y - 38.0 * k),
                    v: V2::new(rng.gen_range(-12.0..12.0), 32.0),
                    life: 0.0,
                    max_life: 1.0,
                    size: 6.0 * k,
                    grow: -2.0 * k,
                    rot: 0.0,
                    spin: 2.0,
                    color: main,
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Shadow => {
                self.sparks.push(Spark {
                    kind: SparkKind::Smoke,
                    p: V2::new(feet.x + off.x, feet.y),
                    v: V2::new(rng.gen_range(-12.0..12.0), -14.0),
                    life: 0.0,
                    max_life: 0.65,
                    size: 9.0 * k,
                    grow: 10.0 * k,
                    rot: 0.0,
                    spin: 0.0,
                    color: [second[0], second[1], second[2], 0.45],
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            Power::Stars => {
                self.sparks.push(Spark {
                    kind: SparkKind::Star,
                    p: body + off,
                    v: V2::new(0.0, -24.0),
                    life: 0.0,
                    max_life: 0.7,
                    size: 7.0 * k,
                    grow: -5.0 * k,
                    rot: 0.0,
                    spin: 2.5,
                    color: main,
                    floor_y: feet.y,
                    fall: 0.0,
                });
            }
            _ => {}
        }
    }

    pub fn draw(&self, fx: &mut FxBuilder, style: &Style, alpha: f32) {
        let main = hex_rgba(&style.accent);
        // Lightning trail
        if self.bolt_pts.len() >= 2 {
            for i in 1..self.bolt_pts.len() {
                let (a, age_a) = self.bolt_pts[i - 1];
                let (b, _) = self.bolt_pts[i];
                let fade = (1.0 - age_a / 0.34).clamp(0.0, 1.0) * alpha;
                fx.line(a, b, 5.5, [main[0], main[1], main[2], 0.55 * fade]);
                fx.line(a, b, 2.0, [1.0, 1.0, 1.0, 0.95 * fade]);
            }
        }

        for sp in &self.sparks {
            let fade = (1.0 - sp.life / sp.max_life).clamp(0.0, 1.0) * alpha;
            let c = [sp.color[0], sp.color[1], sp.color[2], sp.color[3] * fade];
            match sp.kind {
                SparkKind::Flame => {
                    fx.circle(sp.p, sp.size, 8, [c[0], c[1], c[2], c[3] * 0.85]);
                    fx.circle(sp.p, sp.size * 0.48, 6, [1.0, 0.97, 0.8, 0.9 * fade]);
                }
                SparkKind::Flake => {
                    for arm in 0..3 {
                        let a = sp.rot + arm as f32 * PI / 3.0;
                        let d = V2::new(a.cos() * sp.size, a.sin() * sp.size);
                        fx.line(sp.p - d, sp.p + d, 2.0, c);
                    }
                }
                SparkKind::Star => {
                    fx.star(sp.p, sp.size, sp.size * 0.35, 4, sp.rot, c);
                    fx.circle(sp.p, sp.size * 0.32, 6, [1.0, 1.0, 1.0, fade]);
                }
                SparkKind::Ring => {
                    fx.ellipse(sp.p, sp.size, sp.size * 0.42, 20, [0.0, 0.0, 0.0, 0.0]);
                    fx.ring(sp.p, sp.size, sp.size * 0.42, 3.0, 24, c);
                }
                SparkKind::Smoke => {
                    fx.circle(sp.p, sp.size, 10, c);
                }
                SparkKind::Rock => {
                    fx.star(sp.p, sp.size, sp.size * 0.82, 4, sp.rot, c);
                }
                SparkKind::Bolt => {
                    let end = V2::new(
                        sp.p.x + sp.rot.cos() * sp.size,
                        sp.p.y + sp.rot.sin() * sp.size,
                    );
                    let mid = (sp.p + end) * 0.5
                        + V2::new(-sp.rot.sin(), sp.rot.cos()) * (sp.size * 0.25 * (sp.life * 40.0).sin());
                    fx.line(sp.p, mid, 4.0, [c[0], c[1], c[2], c[3] * 0.6]);
                    fx.line(mid, end, 3.5, [c[0], c[1], c[2], c[3] * 0.6]);
                    fx.line(sp.p, mid, 1.6, [1.0, 1.0, 1.0, fade]);
                    fx.line(mid, end, 1.4, [1.0, 1.0, 1.0, fade]);
                }
            }
        }
    }
}

/// Throwable screen yarn ball.
pub struct YarnBall {
    pub present: bool,
    pub c: V2, // screen px, origin top-left
    pub v: V2,
    pub spin: f32,
    last_p: Option<V2>,
}

impl Default for YarnBall {
    fn default() -> Self {
        Self {
            present: false,
            c: V2::new(400.0, 400.0),
            v: V2::default(),
            spin: 0.0,
            last_p: None,
        }
    }
}

impl YarnBall {
    pub fn toss(&mut self, from: V2) {
        let mut rng = rand::thread_rng();
        self.present = true;
        self.c = from;
        self.v = V2::new(
            rng.gen_range(380.0..620.0) * if rng.gen_bool(0.5) { 1.0 } else { -1.0 },
            rng.gen_range(-300.0..300.0),
        );
    }

    pub fn remove(&mut self) {
        self.present = false;
    }

    pub fn step(&mut self, dt: f32, pointer: V2, screen_w: f32, screen_h: f32) {
        if !self.present {
            return;
        }
        let r = 17.0;
        let last = self.last_p.unwrap_or(pointer);
        let pv = (pointer - last) * (1.0 / dt.max(0.001));
        self.last_p = Some(pointer);

        let off = self.c - pointer;
        let dd = off.len();
        let sp = pv.len();
        if dd < r + 8.0 && sp > 360.0 {
            let n = off * (1.0 / dd.max(1.0));
            let push = (sp * 0.45).min(700.0);
            self.v = n * (push * 0.4) + pv * (push / sp);
        }
        self.c = self.c + self.v * dt;
        self.spin -= self.v.x * dt / r;
        let damp = (-1.5 * dt).exp();
        self.v = self.v * damp;
        if self.v.len() < 3.0 {
            self.v = V2::default();
        }
        if self.c.x < r {
            self.c.x = r;
            self.v.x = self.v.x.abs() * 0.7;
        }
        if self.c.x > screen_w - r {
            self.c.x = screen_w - r;
            self.v.x = -self.v.x.abs() * 0.7;
        }
        if self.c.y < r {
            self.c.y = r;
            self.v.y = self.v.y.abs() * 0.7;
        }
        if self.c.y > screen_h - r {
            self.c.y = screen_h - r;
            self.v.y = -self.v.y.abs() * 0.7;
        }
    }

    pub fn draw(&self, fx: &mut FxBuilder, look: Look) {
        if !self.present {
            return;
        }
        let r = 16.0;
        let col = hex_rgba(look.accent_hex());
        let dark = hex_rgba(look.dark_hex());
        fx.ellipse(
            V2::new(self.c.x + 4.0, self.c.y + r * 0.85),
            r * 1.05,
            r * 0.34,
            16,
            [0.0, 0.0, 0.0, 0.16],
        );
        // White outline
        fx.circle(self.c, r + 2.0, 20, [1.0, 1.0, 1.0, 1.0]);
        fx.circle(self.c, r, 20, col);
        for g in [0.5_f32, -1.0, 2.2] {
            let a = self.spin + g;
            let p0 = V2::new(self.c.x + a.cos() * r * 0.8, self.c.y + a.sin() * r * 0.8);
            let p1 = V2::new(self.c.x - a.cos() * r * 0.8, self.c.y - a.sin() * r * 0.8);
            fx.line(p0, p1, 1.4, dark);
        }
    }
}

/// Draw cat-local effects (toys, tap ticks, dizzy stars, purr hearts, sleep Zzz marks).
pub fn draw_cat_effects(
    fx: &mut FxBuilder,
    follower: &Follower,
    rig: &RigFrame,
    style: &Style,
    look: Look,
    k: f32,
    screen_h: f32,
    alpha: f32,
) {
    let a = &follower.anim;
    let to_screen = |canvas_pt: V2| -> V2 {
        V2::new(
            follower.pos.x + (canvas_pt.x - 120.0) * k,
            screen_h - (follower.pos.y + (canvas_pt.y - 58.0) * k),
        )
    };

    // Toy during Play
    if a.toy_show > 0.02 {
        let (sp, turn, _) = a.toy.spot(a.toy_time);
        let ch = a.heading.cos();
        let sh = a.heading.sin();
        let wx = sp.x * ch - sp.y * sh;
        let wy = sp.x * sh + sp.y * ch;
        let toy_canvas = V2::new(120.0 + wx, wy * CAM_S + sp.z * CAM_C + 58.0);
        let ground_canvas = V2::new(120.0 + wx + sp.z * 0.24, wy * CAM_S + 57.0);
        let tc = to_screen(toy_canvas);
        let gc = to_screen(ground_canvas);
        let sc = k * a.toy_show;
        let far = (1.0 - sp.z / 90.0).max(0.4);
        fx.ellipse(gc, 11.0 * sc * far, 4.5 * sc * far, 12, [0.0, 0.0, 0.0, 0.16 * alpha]);
        match a.toy {
            Plaything::Yarn | Plaything::None | Plaything::Any => {
                let col = hex_rgba(look.accent_hex());
                fx.circle(tc, 10.5 * sc, 16, [1.0, 1.0, 1.0, alpha]);
                fx.circle(tc, 8.8 * sc, 16, [col[0], col[1], col[2], alpha]);
                let p0 = tc + V2::new(turn.cos(), turn.sin()) * (7.0 * sc);
                let p1 = tc - V2::new(turn.cos(), turn.sin()) * (7.0 * sc);
                fx.line(p0, p1, 1.5 * sc, hex_rgba(look.dark_hex()));
            }
            Plaything::Mouse => {
                let body = [0.58, 0.60, 0.64, alpha];
                let pink = [0.95, 0.62, 0.68, alpha];
                fx.ellipse(tc, 11.0 * sc, 6.5 * sc, 14, [1.0, 1.0, 1.0, alpha]);
                fx.ellipse(tc, 9.2 * sc, 5.2 * sc, 14, body);
                fx.circle(tc + V2::new(8.0 * sc, 0.0), 2.2 * sc, 8, pink);
                fx.circle(tc + V2::new(4.0 * sc, -4.5 * sc), 3.0 * sc, 8, pink);
                fx.line(tc - V2::new(9.0 * sc, 0.0), tc - V2::new(19.0 * sc, 3.0 * sc), 2.0 * sc, pink);
            }
            Plaything::Feather => {
                let top = V2::new(tc.x, (tc.y - 90.0 * k).max(0.0));
                fx.line(top, tc, 1.2 * sc, [0.9, 0.9, 0.9, 0.7 * alpha]);
                let cols = [
                    [0.2, 0.78, 0.78, alpha],
                    [0.98, 0.55, 0.25, alpha],
                    [0.95, 0.42, 0.68, alpha],
                ];
                for (i, col) in cols.iter().enumerate() {
                    let ang = turn + (i as f32 - 1.0) * 0.45 - PI * 0.5;
                    let tip = tc + V2::new(ang.cos(), ang.sin()) * (14.0 * sc);
                    fx.line(tc, tip, 5.5 * sc, *col);
                }
            }
            Plaything::Fish => {
                let blue = [0.28, 0.62, 0.92, alpha];
                let orange = [0.96, 0.62, 0.22, alpha];
                fx.ellipse(tc, 13.0 * sc, 7.2 * sc, 14, [1.0, 1.0, 1.0, alpha]);
                fx.ellipse(tc, 11.2 * sc, 5.8 * sc, 14, blue);
                fx.tri(
                    tc - V2::new(10.0 * sc, 0.0),
                    tc - V2::new(19.0 * sc, 6.0 * sc),
                    tc - V2::new(19.0 * sc, -6.0 * sc),
                    orange,
                );
                fx.circle(tc + V2::new(6.0 * sc, -1.5 * sc), 1.6 * sc, 6, [1.0, 1.0, 1.0, alpha]);
            }
        }
    }

    // Tap marks
    if matches!(a.act, Act::LeftPaw | Act::RightPaw | Act::BothPaws) && a.t >= 0.09 && a.t <= 0.39 {
        let q = (a.t - 0.09) / 0.30;
        let paw = to_screen(rig.paw);
        let fade = (1.0 - q) * alpha;
        for i in 0..5 {
            let ang = a.heading + (i as f32 - 2.0) * 0.55;
            let dir = V2::new(ang.cos(), -ang.sin());
            let r0 = (10.0 + q * 16.0) * k;
            let r1 = (18.0 + q * 22.0) * k;
            fx.line(paw + dir * r0, paw + dir * r1, 4.0 * k, [1.0, 1.0, 1.0, 0.85 * fade]);
            fx.line(paw + dir * r0, paw + dir * r1, 2.0 * k, [0.15, 0.15, 0.15, fade]);
        }
    }

    // Purr hearts
    if a.act == Act::Purr {
        let head = to_screen(rig.head);
        let col = hex_rgba(&style.accent);
        for i in 0..4 {
            let phase = (a.t - i as f32 * 0.25) / 1.5;
            if phase > 0.0 && phase < 1.0 {
                let side = if i % 2 == 0 { -1.0 } else { 1.0 };
                let p = V2::new(
                    head.x + side * (16.0 + phase * 10.0) * k,
                    head.y - (26.0 + phase * 38.0) * k,
                );
                let fade = (1.0 - phase) * alpha;
                fx.heart(p, (7.0 + phase * 2.0) * k, [1.0, 1.0, 1.0, fade]);
                fx.heart(p, (5.5 + phase * 1.5) * k, [col[0], col[1], col[2], fade]);
            }
        }
    }

    // Dizzy orbiting stars
    if a.act == Act::Fall && a.t > 0.8 {
        let head = to_screen(rig.head);
        let fade = ((2.6 - a.t) * 2.5).clamp(0.0, 1.0) * alpha;
        let col = hex_rgba(&style.accent);
        for i in 0..5 {
            let ang = a.time * 4.2 + i as f32 / 5.0 * 2.0 * PI;
            let p = V2::new(
                head.x + ang.cos() * 23.0 * k,
                head.y - 28.0 * k + ang.sin() * 7.0 * k,
            );
            fx.star(p, 7.2 * k, 3.2 * k, 5, ang, [1.0, 1.0, 1.0, fade]);
            fx.star(p, 5.4 * k, 2.4 * k, 5, ang, [col[0], col[1], col[2], fade]);
        }
    }

    // Sleep floating Z bubbles
    if a.act == Act::Sleep && a.t > 1.2 {
        let head = to_screen(rig.head);
        for i in 0..3 {
            let q = ((a.time + i as f32 * 0.9) / 2.7).fract();
            let p = V2::new(head.x + (18.0 + q * 24.0) * k, head.y - (20.0 + q * 44.0) * k);
            let s = (5.0 + q * 5.0) * k;
            let fade = (q * 4.0).min(1.0) * (1.0 - q) * alpha;
            let col = [0.22, 0.22, 0.28, fade];
            let halo = [1.0, 1.0, 1.0, fade * 0.9];
            // Draw crisp geometric "Z"
            let tl = V2::new(p.x - s, p.y - s);
            let tr = V2::new(p.x + s, p.y - s);
            let bl = V2::new(p.x - s, p.y + s);
            let br = V2::new(p.x + s, p.y + s);
            for (w, c) in [(4.2 * k, halo), (2.2 * k, col)] {
                fx.line(tl, tr, w, c);
                fx.line(tr, bl, w, c);
                fx.line(bl, br, w, c);
            }
        }
    }
}
