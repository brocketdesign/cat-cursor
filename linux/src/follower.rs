use rand::Rng;
use std::f32::consts::PI;
use crate::math::{wrap_angle, V2};
use crate::pose::{Act, Animator};
use crate::rig::project_ground;
use crate::toys::Plaything;

#[derive(Clone, Copy, Debug, Default)]
pub struct MouseSample {
    pub p: V2, // canvas/screen coords with Y UP (like macOS) so follower math matches 1:1
    pub left: bool,
    pub right: bool,
    pub other: bool,
    pub left_clicks: i32,
    pub right_clicks: i32,
    pub other_clicks: i32,
    pub scroll: f32,
    pub volume: Option<f32>,
    pub busy: bool,
    pub small: bool,
    pub typed: bool,
}

pub struct Follower {
    pub anim: Animator,
    pub pos: V2,
    pub size: f32,
    pub allow_sleep: bool,
    pub toy: Plaything,
    pub shrink: f32,
    pub idle: f64,
    pub gap: f32,
    pub cue: Option<Act>,
    pub calm: f64,
    last: Option<V2>,
    trail: Option<V2>,
    velocity: f64,
    wanted: f32,
    down_at: Option<V2>,
    dragging: bool,
    scroll_idle: f64,
    reversals: Vec<(f64, f64)>,
    dir_x: f32,
    run_x: f32,
    run_start: f64,
    clock: f64,
    cooldown: f64,
    next_stretch: f64,
    play_from: f64,
    play_for: f64,
}

impl Default for Follower {
    fn default() -> Self {
        Self {
            anim: Animator::default(),
            pos: V2::new(400.0, 400.0),
            size: 1.0,
            allow_sleep: true,
            toy: Plaything::None,
            shrink: 1.0,
            idle: 0.0,
            gap: 0.0,
            cue: None,
            calm: 0.0,
            last: None,
            trail: None,
            velocity: 0.0,
            wanted: -2.3,
            down_at: None,
            dragging: false,
            scroll_idle: 9.0,
            reversals: Vec::new(),
            dir_x: 0.0,
            run_x: 0.0,
            run_start: 0.0,
            clock: 0.0,
            cooldown: 0.0,
            next_stretch: 14.0,
            play_from: 12.0,
            play_for: 15.0,
        }
    }
}

impl Follower {
    pub fn jump(&mut self, p: V2) {
        self.pos = p;
        self.last = Some(p);
        self.trail = Some(p);
    }

    fn paw_offset(h: f32, k: f32) -> V2 {
        let g = project_ground(h.cos() * 33.0, h.sin() * 33.0);
        V2::new(g.x * k, g.y * k - 1.0)
    }

    pub fn step(&mut self, dt: f64, m: MouseSample) {
        let dt_f = dt.clamp(0.001, 0.05) as f32;
        self.clock += dt;
        self.cooldown = (self.cooldown - dt).max(0.0);
        self.scroll_idle += dt;
        self.cue = None;

        let target_shrink = if m.small { 0.62 } else { 1.0 };
        self.shrink += (target_shrink - self.shrink) * (1.0 - (-12.0 * dt_f).exp());
        let k = (self.size * self.shrink).max(0.1);

        let last = self.last.unwrap_or(m.p);
        let dx = m.p.x - last.x;
        let dy = m.p.y - last.y;
        let moved = (dx * dx + dy * dy).sqrt();
        self.last = Some(m.p);

        let clicks = m.left_clicks + m.right_clicks + m.other_clicks;
        let was_idle = self.idle;
        let mut rng = rand::thread_rng();
        if moved > 0.5 || clicks > 0 || m.scroll != 0.0 {
            self.idle = 0.0;
            if was_idle > 0.0 {
                self.next_stretch = rng.gen_range(12.0..17.0);
            }
        } else {
            self.idle += dt;
        }
        if self.idle == 0.0 || m.typed {
            if self.calm > 0.0 {
                self.play_from = rng.gen_range(11.0..14.0);
                self.play_for = rng.gen_range(14.0..20.0);
            }
            self.calm = 0.0;
        } else {
            self.calm += dt;
        }

        // Shake-to-dizzy / gentle-to-purr detection
        let mut shake: Option<Act> = None;
        if dx != 0.0 {
            if dx * self.dir_x < 0.0 {
                if self.run_x.abs() > 14.0 && (self.clock - self.run_start) < 0.6 {
                    let spd = (self.run_x.abs() as f64) / (self.clock - self.run_start).max(0.01);
                    self.reversals.push((self.clock, spd));
                }
                self.run_x = 0.0;
                self.run_start = self.clock;
            }
            self.run_x += dx;
            self.dir_x = dx;
        }
        let clock = self.clock;
        self.reversals.retain(|(at, _)| clock - *at < 1.3);
        if self.reversals.len() >= 5 && self.cooldown <= 0.0 && !m.left {
            let v: f64 =
                self.reversals.iter().map(|(_, s)| *s).sum::<f64>() / self.reversals.len() as f64;
            shake = Some(if v > 1100.0 { Act::Fall } else { Act::Purr });
            self.reversals.clear();
            self.cooldown = 3.0;
        }

        // Leash heading
        let mut trail = self.trail.unwrap_or(m.p);
        let reach_leash = 12.0 * k;
        let to_p = m.p - trail;
        let leash = to_p.len();
        if leash > reach_leash + 1e-3 {
            let pull = to_p * (1.0 - reach_leash / leash);
            trail = trail + pull;
            self.wanted = (pull.y / 0.62).atan2(pull.x);
        } else if self.idle > 0.35
            && !m.left
            && self.anim.act != Act::Fall
            && self.anim.act != Act::Purr
        {
            self.wanted = if self.wanted.cos() <= 0.0 {
                -2.35
            } else {
                -0.8
            };
        }
        self.trail = Some(trail);

        let locked = (self.anim.act == Act::Fall || self.anim.act == Act::Purr)
            && !self.anim.finished();
        if !locked {
            let mut turn = wrap_angle(self.wanted - self.anim.heading);
            if turn.abs() > 2.2
                && self.wanted.sin() < 0.4
                && (self.anim.heading + turn * 0.5).sin() > 0.1
            {
                turn = if turn > 0.0 {
                    turn - 2.0 * PI
                } else {
                    turn + 2.0 * PI
                };
            }
            let max_turn = dt_f * 15.0;
            let now = (turn * (1.0 - (-18.0 * dt_f).exp())).clamp(-max_turn, max_turn);
            self.anim.heading = wrap_angle(self.anim.heading + now);
            let tr = now / dt_f;
            self.anim.turn_rate += (tr - self.anim.turn_rate) * (1.0 - (-20.0 * dt_f).exp());
        } else {
            self.anim.turn_rate *= 0.85;
        }

        // Follow goal
        let goal = m.p - Self::paw_offset(self.anim.heading, k);
        let err_vec = goal - self.pos;
        let err = err_vec.len();
        self.gap = err;
        let pull_in = if locked {
            (1.0 - 90.0 / err.max(1.0)).max(0.0)
        } else {
            1.0
        };
        let f = (1.0 - (-(if m.left { 22.0 } else { 11.0 }) * dt_f).exp()) * pull_in;
        let step_vec = err_vec * f;
        self.pos = self.pos + step_vec;
        let speed_px = step_vec.len() / dt_f;
        let unit = speed_px / k;
        let dv = (speed_px as f64 - self.velocity) * (1.0 - (-9.0 * dt as f64).exp());
        self.velocity += dv;
        self.anim.push = ((dv / dt) / 2200.0).clamp(-1.0, 1.0) as f32;

        // Track drag
        if m.left_clicks > 0 {
            self.down_at = Some(m.p);
            self.dragging = false;
        }
        if m.left {
            if let Some(da) = self.down_at {
                if (m.p - da).len() > 6.0 {
                    self.dragging = true;
                }
            }
        } else {
            self.down_at = None;
            self.dragging = false;
        }
        self.anim.held = m.left || m.right || m.other;

        if m.scroll != 0.0 {
            self.scroll_idle = 0.0;
            self.anim.roll_speed =
                (m.scroll.abs() * 1.1 + 4.0).clamp(4.0, 16.0) * if m.scroll > 0.0 { -1.0 } else { 1.0 };
        }

        let moving = unit > 26.0 || err > 9.0 * k;
        let prev_act = self.anim.act;

        // Action priority
        if let Some(shk) = shake {
            self.anim.play(shk, true);
            if shk == Act::Fall {
                self.anim.heading = if self.anim.heading.cos() <= 0.0 {
                    -2.75
                } else {
                    -0.4
                };
                self.wanted = self.anim.heading;
            }
            self.cue = Some(shk);
        } else if m.left_clicks > 0 {
            self.anim.play(Act::LeftPaw, true);
            self.cue = Some(Act::LeftPaw);
        } else if m.right_clicks > 0 {
            self.anim.play(Act::RightPaw, true);
            self.cue = Some(Act::RightPaw);
        } else if m.other_clicks > 0 {
            self.anim.play(Act::BothPaws, true);
            self.cue = Some(Act::BothPaws);
        } else if self.dragging && m.left {
            self.anim.play(Act::Drag, false);
        } else if let Some(vol) = m.volume {
            self.anim.loudness = vol.clamp(0.35, 1.0);
            let was_meow = self.anim.act == Act::Meow;
            self.anim.play(Act::Meow, true);
            if was_meow {
                self.anim.step(0.13);
            }
            self.cue = Some(Act::Meow);
        } else if self.anim.act.duration().is_some()
            && !self.anim.finished()
            && !(moving
                && matches!(self.anim.act, Act::Stretch | Act::Wake)
                && err > 70.0 * k)
        {
            // Keep playing current timed action
        } else if self.scroll_idle < 0.32 && (m.scroll.abs() > 0.0 || self.anim.act == Act::Roll) {
            let was_roll = self.anim.act == Act::Roll;
            self.anim.play(Act::Roll, false);
            if !was_roll {
                self.cue = Some(Act::Roll);
            }
        } else if moving {
            if self.anim.act == Act::Sleep && self.anim.t > 3.0 && err < 90.0 * k {
                self.anim.play(Act::Wake, false);
            } else {
                let run_thresh = if self.anim.act == Act::Run {
                    190.0
                } else {
                    260.0
                };
                self.anim.play(
                    if unit > run_thresh {
                        Act::Run
                    } else {
                        Act::Walk
                    },
                    false,
                );
            }
        } else if m.busy {
            self.anim.play(Act::Loading, false);
        } else if self.anim.act == Act::Sleep && self.idle < 0.1 {
            self.anim.play(Act::Wake, false);
        } else if self.idle > if self.toy == Plaything::None { 40.0 } else { 80.0 }
            && self.allow_sleep
        {
            self.anim.play(Act::Sleep, false);
        } else if self.toy != Plaything::None && self.calm > self.play_from {
            if self.calm < self.play_from + self.play_for {
                self.anim.toys = self.toy;
                self.anim.play(Act::Play, false);
            } else {
                self.play_from = self.calm + rng.gen_range(8.0..14.0);
                self.play_for = rng.gen_range(14.0..20.0);
                self.anim.play(Act::Sit, false);
            }
        } else if self.idle > 6.0 {
            if self.idle > self.next_stretch {
                self.anim.play(Act::Stretch, true);
                self.next_stretch = self.idle + rng.gen_range(14.0..24.0);
            } else {
                self.anim.play(Act::Sit, false);
            }
        } else {
            self.anim.play(Act::Idle, false);
        }

        if prev_act != self.anim.act && self.anim.act == Act::Roll && self.cue.is_none() {
            self.cue = Some(Act::Roll);
        }

        self.anim.gait = if self.anim.act == Act::Run {
            (unit / 120.0).clamp(2.0, 3.4)
        } else {
            (unit / 55.0).clamp(1.1, 2.6)
        };
        self.anim.step(dt_f);
    }
}
