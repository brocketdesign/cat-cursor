use rand::Rng;
use serde::{Deserialize, Serialize};
use std::f32::consts::PI;
use crate::lang::tr;
use crate::math::{clamp01, smooth, V3};
use crate::pose::Pose;

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Plaything {
    None,
    Any,
    Yarn,
    Mouse,
    Feather,
    Fish,
}

impl Plaything {
    pub const ALL: [Plaything; 6] = [
        Plaything::None,
        Plaything::Any,
        Plaything::Yarn,
        Plaything::Mouse,
        Plaything::Feather,
        Plaything::Fish,
    ];
    pub const REAL: [Plaything; 4] = [
        Plaything::Yarn,
        Plaything::Mouse,
        Plaything::Feather,
        Plaything::Fish,
    ];

    pub fn raw(self) -> &'static str {
        match self {
            Plaything::None => "none",
            Plaything::Any => "any",
            Plaything::Yarn => "yarn",
            Plaything::Mouse => "mouse",
            Plaything::Feather => "feather",
            Plaything::Fish => "fish",
        }
    }

    pub fn label(self) -> String {
        tr(&format!("toy.{}", self.raw()))
    }

    pub fn pick(self) -> Plaything {
        match self {
            Plaything::Any => {
                let mut rng = rand::thread_rng();
                Plaything::REAL[rng.gen_range(0..Plaything::REAL.len())]
            }
            Plaything::None => Plaything::Yarn,
            other => other,
        }
    }

    pub fn happy(self, t: f32) -> bool {
        match self {
            Plaything::Mouse => {
                let u = t.rem_euclid(5.6);
                u > 3.2 && u < 4.6
            }
            Plaything::Fish => {
                let u = t.rem_euclid(6.4);
                u > 2.6 && u < 5.3
            }
            _ => false,
        }
    }

    pub fn spot(self, t: f32) -> (V3, f32, bool) {
        match self {
            Plaything::Yarn | Plaything::None | Plaything::Any => {
                let seg = 0.75;
                let n = (t / seg).floor() as i32;
                let q = (t / seg).fract();
                let side = if n % 2 == 0 { 1.0 } else { -1.0 };
                let high = n.rem_euclid(5) == 4;
                let e = 1.0 - (1.0 - q) * (1.0 - q);
                let y = side * 12.0 * (1.0 - 2.0 * e);
                let z = if high {
                    8.5 + 34.0 * (PI * q).sin()
                } else {
                    8.5 + 4.0 * (PI * q).sin()
                };
                let p = V3::new(38.0, y, z);
                (p, -y / 8.5, false)
            }
            Plaything::Mouse => {
                let u = t.rem_euclid(5.6);
                if u < 2.8 {
                    let g = u / 2.8 * PI * 2.0;
                    let p = V3::new(48.0 + 7.0 * (2.0 * g).sin(), 22.0 * g.sin(), 5.0);
                    let back = g.cos() < 0.0;
                    (p, g * 0.25, back)
                } else if u < 3.1 {
                    let p = V3::new(44.0, (t * 25.0).sin() * 2.0, 5.0);
                    (p, 0.0, false)
                } else if u < 4.6 {
                    let p = V3::new(36.0, (t * 42.0).sin() * 0.7, 5.0);
                    (p, (t * 31.0).sin() * 0.05, false)
                } else {
                    let k = smooth((u - 4.6) / 1.0);
                    (V3::new(36.0 + 12.0 * k, 0.0, 5.0), 0.0, false)
                }
            }
            Plaything::Feather => {
                let p = V3::new(
                    37.0 + 3.0 * (2.3 * t).sin(),
                    15.0 * (1.9 * t).sin(),
                    47.0 + 9.0 * (3.1 * t).sin(),
                );
                let turn = (1.9 * t).cos() * 0.35;
                (p, turn, false)
            }
            Plaything::Fish => {
                let u = t.rem_euclid(6.4);
                let floor = V3::new(42.0, 0.0, 6.0);
                let held = V3::new(-1.0, 0.0, 53.0);
                if u < 2.1 {
                    let q = (u / 0.7).fract();
                    let p = V3::new(42.0 + 2.0 * (u * 5.0).sin(), 5.0 * (u * 3.0).sin(), 6.0 + 13.0 * (PI * q).sin());
                    (p, 0.2 * (u * 6.0).sin(), false)
                } else if u < 2.6 {
                    let k = smooth((u - 2.1) / 0.5);
                    let mut p = floor.mix(held, k);
                    p.z += 12.0 * (PI * k).sin();
                    (p, 0.4 * k, false)
                } else if u < 5.4 {
                    let wiggle = (15.0 * t).sin();
                    let p = held + V3::new(wiggle * 1.5, wiggle * 2.5, 0.0);
                    (p, wiggle * 0.18, false)
                } else {
                    let k = smooth((u - 5.4) / 1.0);
                    (held.mix(floor, k), 0.0, false)
                }
            }
        }
    }

    pub fn apply_pose(self, p: &mut Pose, t: f32) {
        let (sp, _, _) = self.spot(t);
        match self {
            Plaything::Yarn | Plaything::None | Plaything::Any => {
                let seg = 0.75;
                let n = (t / seg).floor() as i32;
                let q = (t / seg).fract();
                let side_left = n % 2 == 0;
                p.hip = V3::new(-15.0, 0.0, 26.0);
                p.chest = V3::new(12.0, 0.0, 22.0);
                p.head = V3::new(25.0, sp.y * 0.25, 38.0 + (sp.z - 8.5) * 0.22);
                p.head_pitch = -0.15 + (sp.z - 8.5) * 0.015;
                p.head_yaw = (sp.y * 0.035).clamp(-0.6, 0.6);
                p.tail_up = 0.9;
                p.tail_side = (t * 3.0).sin() * 0.45;
                p.tail_wave = 0.2;
                if q < 0.35 {
                    let k = (q / 0.35 * PI).sin();
                    let bat = V3::new(31.0, sp.y * 0.6, 9.0 + k * 8.0);
                    if side_left {
                        p.fl = bat;
                    } else {
                        p.fr = bat;
                    }
                } else if q > 0.45 {
                    let k = clamp01((q - 0.45) / 0.3);
                    if side_left {
                        p.fr = V3::new(20.0, -7.0, 5.0 + 11.0 * k);
                    } else {
                        p.fl = V3::new(20.0, 7.0, 5.0 + 11.0 * k);
                    }
                }
            }
            Plaything::Mouse => {
                let u = t.rem_euclid(5.6);
                if u < 2.8 {
                    let wiggle = if u > 1.7 {
                        (t * 20.0).sin() * 4.5
                    } else {
                        (t * 10.0).sin() * 1.5
                    };
                    p.hip = V3::new(-16.0, wiggle, 23.0);
                    p.chest = V3::new(11.0, 0.0, 19.0);
                    p.head = V3::new(24.0, sp.y * 0.22, 33.0);
                    p.head_pitch = -0.22;
                    p.head_yaw = (sp.y * 0.03).clamp(-0.55, 0.55);
                    p.ear_back = 0.25;
                    p.tail_up = 0.35;
                    p.tail_side = -wiggle * 0.1;
                } else if u < 3.1 {
                    let k = (u - 2.8) / 0.3;
                    p.lift = 15.0 * (PI * k).sin();
                    p.fl = V3::new(32.0, 6.0, 8.0);
                    p.fr = V3::new(32.0, -6.0, 8.0);
                    p.head = V3::new(28.0, 0.0, 42.0);
                    p.tail_up = 1.2;
                } else if u < 4.6 {
                    p.hip = V3::new(-12.0, 0.0, 18.0);
                    p.chest = V3::new(13.0, 0.0, 19.0);
                    p.head = V3::new(26.0, 0.0, 34.0);
                    p.fl = V3::new(31.0, 5.0, 5.0);
                    p.fr = V3::new(31.0, -5.0, 5.0);
                    p.head_pitch = -0.2;
                    p.tail_up = 0.7;
                } else {
                    p.hip = V3::new(-10.0, 0.0, 20.0);
                    p.chest = V3::new(6.0, 0.0, 36.0);
                    p.head = V3::new(13.0, 0.0, 58.0);
                }
            }
            Plaything::Feather => {
                let c = t / 0.7;
                let q = c.fract();
                let jump = (c.floor() as i32).rem_euclid(4) == 3 && q < 0.6;
                p.hip = V3::new(-10.0, 0.0, 21.0);
                p.chest = V3::new(5.0, 0.0, 44.0);
                p.head = V3::new(12.0, sp.y * 0.2, 68.0);
                p.head_pitch = 0.55;
                p.head_yaw = (sp.y * 0.03).clamp(-0.5, 0.5);
                let swat = (PI * q).sin();
                p.fl = V3::new(22.0 + swat * 10.0, 7.0 + sp.y * 0.3, 35.0 + swat * 16.0);
                p.fr = V3::new(22.0 + (1.0 - swat) * 8.0, -7.0 + sp.y * 0.3, 34.0 + (1.0 - swat) * 14.0);
                if jump {
                    p.lift = 16.0 * (PI * q / 0.6).sin();
                }
                p.tail_up = 0.85;
                p.tail_side = (t * 4.0).sin() * 0.5;
            }
            Plaything::Fish => {
                let u = t.rem_euclid(6.4);
                if u < 2.1 {
                    let q = (u / 0.7).fract();
                    let left = ((u / 0.7).floor() as i32) % 2 == 0;
                    p.hip = V3::new(-14.0, 0.0, 24.0);
                    p.chest = V3::new(13.0, 0.0, 22.0);
                    p.head = V3::new(25.0, 0.0, 38.0);
                    let bat = V3::new(34.0, if left { 4.0 } else { -4.0 }, 8.0 + 14.0 * (PI * q).sin());
                    if left {
                        p.fl = bat;
                    } else {
                        p.fr = bat;
                    }
                    p.head_pitch = -0.1;
                } else if u < 5.4 {
                    p.roll_x = PI * 0.92;
                    p.lift = 2.0;
                    p.hip = V3::new(-15.0, 0.0, 30.0);
                    p.chest = V3::new(11.0, 0.0, 32.0);
                    p.head = V3::new(24.0, 0.0, 48.0);
                    p.head_pitch = -0.5;
                    let kick = (15.0 * t).sin() * 6.0;
                    p.fl = V3::new(16.0, 6.0, 24.0);
                    p.fr = V3::new(16.0, -6.0, 24.0);
                    p.hl = V3::new(-8.0 + kick, 6.5, 22.0);
                    p.hr = V3::new(-8.0 - kick, -6.5, 22.0);
                    p.tail_up = 0.2;
                } else {
                    p.hip = V3::new(-15.0, 0.0, 26.0);
                    p.chest = V3::new(12.0, 0.0, 24.0);
                    p.head = V3::new(24.0, 0.0, 42.0);
                }
            }
        }
    }
}
