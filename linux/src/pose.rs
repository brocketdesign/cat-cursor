use rand::Rng;
use std::f32::consts::PI;
use crate::math::{clamp01, frac, smooth, wrap_angle, V3};
use crate::toys::Plaything;

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Act {
    Idle,
    Walk,
    Run,
    Sit,
    Loading,
    Sleep,
    Wake,
    LeftPaw,
    RightPaw,
    BothPaws,
    Drag,
    Fall,
    Purr,
    Stretch,
    Meow,
    Roll,
    Play,
}

impl Act {
    #[allow(dead_code)]
    pub const ALL: [Act; 17] = [
        Act::Idle,
        Act::Walk,
        Act::Run,
        Act::Sit,
        Act::Loading,
        Act::Sleep,
        Act::Wake,
        Act::LeftPaw,
        Act::RightPaw,
        Act::BothPaws,
        Act::Drag,
        Act::Fall,
        Act::Purr,
        Act::Stretch,
        Act::Meow,
        Act::Roll,
        Act::Play,
    ];

    pub fn raw(self) -> &'static str {
        match self {
            Act::Idle => "idle",
            Act::Walk => "walk",
            Act::Run => "run",
            Act::Sit => "sit",
            Act::Loading => "loading",
            Act::Sleep => "sleep",
            Act::Wake => "wake",
            Act::LeftPaw => "leftPaw",
            Act::RightPaw => "rightPaw",
            Act::BothPaws => "bothPaws",
            Act::Drag => "drag",
            Act::Fall => "fall",
            Act::Purr => "purr",
            Act::Stretch => "stretch",
            Act::Meow => "meow",
            Act::Roll => "roll",
            Act::Play => "play",
        }
    }

    pub fn duration(self) -> Option<f32> {
        match self {
            Act::LeftPaw | Act::RightPaw => Some(0.42),
            Act::BothPaws => Some(0.5),
            Act::Fall => Some(2.6),
            Act::Purr => Some(2.0),
            Act::Stretch => Some(1.3),
            Act::Wake => Some(0.9),
            Act::Meow => Some(1.1),
            _ => None,
        }
    }
}

#[derive(Clone, Copy, Debug)]
#[repr(C)]
pub struct Pose {
    pub hip: V3,
    pub chest: V3,
    pub head: V3,
    pub fl: V3,
    pub fr: V3,
    pub hl: V3,
    pub hr: V3,
    pub tail_base: V3,
    pub head_yaw: f32,
    pub head_pitch: f32,
    pub head_roll: f32,
    pub ear_back: f32,
    pub tail_up: f32,
    pub tail_curl: f32,
    pub tail_side: f32,
    pub tail_side_curl: f32,
    pub roll_x: f32,
    pub roll_y: f32,
    pub lift: f32,
    pub hip_r: f32,
    pub chest_r: f32,
    pub eye_open: f32,
    pub mouth: f32,
    pub tuck: f32,
    pub squash: f32,
    pub tail_wave: f32,
}

impl Default for Pose {
    fn default() -> Self {
        Self {
            hip: V3::new(-17.0, 0.0, 33.0),
            chest: V3::new(11.0, 0.0, 34.0),
            head: V3::new(23.0, 0.0, 58.0),
            fl: V3::new(13.0, 7.0, 5.0),
            fr: V3::new(13.0, -7.0, 5.0),
            hl: V3::new(-20.0, 7.5, 5.0),
            hr: V3::new(-20.0, -7.5, 5.0),
            tail_base: V3::new(-11.0, 0.0, 7.0),
            head_yaw: 0.0,
            head_pitch: 0.24,
            head_roll: 0.0,
            ear_back: 0.0,
            tail_up: 0.98,
            tail_curl: 0.135,
            tail_side: 0.0,
            tail_side_curl: 0.0,
            roll_x: 0.0,
            roll_y: 0.0,
            lift: 0.0,
            hip_r: 14.5,
            chest_r: 13.5,
            eye_open: 1.0,
            mouth: 0.0,
            tuck: 0.0,
            squash: 0.0,
            tail_wave: 0.1,
        }
    }
}

const POSE_FLOATS: usize = std::mem::size_of::<Pose>() / std::mem::size_of::<f32>();

impl Pose {
    pub fn still() -> Self {
        Self {
            hip: V3::default(),
            chest: V3::default(),
            head: V3::default(),
            fl: V3::default(),
            fr: V3::default(),
            hl: V3::default(),
            hr: V3::default(),
            tail_base: V3::default(),
            head_yaw: 0.0,
            head_pitch: 0.0,
            head_roll: 0.0,
            ear_back: 0.0,
            tail_up: 0.0,
            tail_curl: 0.0,
            tail_side: 0.0,
            tail_side_curl: 0.0,
            roll_x: 0.0,
            roll_y: 0.0,
            lift: 0.0,
            hip_r: 0.0,
            chest_r: 0.0,
            eye_open: 0.0,
            mouth: 0.0,
            tuck: 0.0,
            squash: 0.0,
            tail_wave: 0.0,
        }
    }

    fn speed() -> Self {
        let feet = V3::splat(1.5);
        let one = V3::splat(1.0);
        Self {
            hip: one,
            chest: one,
            head: V3::splat(0.82),
            fl: feet,
            fr: feet,
            hl: feet,
            hr: feet,
            tail_base: one,
            head_yaw: 0.8,
            head_pitch: 0.8,
            head_roll: 0.7,
            ear_back: 0.95,
            tail_up: 0.55,
            tail_curl: 0.42,
            tail_side: 0.5,
            tail_side_curl: 0.4,
            roll_x: 0.8,
            roll_y: 0.8,
            lift: 1.0,
            hip_r: 1.0,
            chest_r: 1.0,
            eye_open: 2.0,
            mouth: 1.4,
            tuck: 1.2,
            squash: 0.9,
            tail_wave: 0.6,
        }
    }

    fn calm() -> Self {
        let feet = V3::splat(1.0);
        let body = V3::splat(0.68);
        Self {
            hip: body,
            chest: body,
            head: V3::splat(0.55),
            fl: feet,
            fr: feet,
            hl: feet,
            hr: feet,
            tail_base: V3::splat(1.0),
            head_yaw: 0.6,
            head_pitch: 0.5,
            head_roll: 0.5,
            ear_back: 0.35,
            tail_up: 0.75,
            tail_curl: 0.7,
            tail_side: 0.5,
            tail_side_curl: 0.55,
            roll_x: 0.8,
            roll_y: 1.0,
            lift: 0.8,
            hip_r: 0.6,
            chest_r: 0.6,
            eye_open: 1.0,
            mouth: 0.7,
            tuck: 1.0,
            squash: 0.34,
            tail_wave: 1.0,
        }
    }

    fn as_slice(&self) -> &[f32; POSE_FLOATS] {
        unsafe { &*(self as *const Pose as *const [f32; POSE_FLOATS]) }
    }

    fn as_slice_mut(&mut self) -> &mut [f32; POSE_FLOATS] {
        unsafe { &mut *(self as *mut Pose as *mut [f32; POSE_FLOATS]) }
    }

    pub fn spring(a: &mut Pose, v: &mut Pose, goal: &Pose, rate: f32, dt: f32) {
        let steps = ((dt * 240.0).ceil() as usize).max(1);
        let h = dt / steps as f32;
        let sp = Self::speed();
        let cm = Self::calm();
        let x = a.as_slice_mut();
        let u = v.as_slice_mut();
        let g = goal.as_slice();
        let s = sp.as_slice();
        let c = cm.as_slice();
        for i in 0..POSE_FLOATS {
            let w = rate * s[i];
            let ww_h = w * w * h;
            let damp = 1.0 + 2.0 * c[i] * w * h;
            for _ in 0..steps {
                u[i] = (u[i] + ww_h * (g[i] - x[i])) / damp;
                x[i] += u[i] * h;
            }
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum EyeMode {
    Open = 0,
    Happy = 1,
    Closed = 2,
    Dizzy = 3,
}

impl EyeMode {
    pub fn raw(self) -> f32 {
        self as i32 as f32
    }
}

pub struct Animator {
    pub act: Act,
    pub t: f32,
    pub time: f32,
    pub pose: Pose,
    motion: Pose,
    pub turn_rate: f32,
    pub push: f32,
    pub heading: f32,
    pub phase: f32,
    pub gait: f32,
    pub held: bool,
    pub roll_angle: f32,
    pub roll_speed: f32,
    pub loudness: f32,
    pub wind: f32,
    blink_at: f32,
    twitch_at: f32,
    pub toys: Plaything,
    pub toy: Plaything,
    pub toy_time: f32,
    pub toy_show: f32,
}

impl Default for Animator {
    fn default() -> Self {
        Self {
            act: Act::Idle,
            t: 0.0,
            time: 0.0,
            pose: Pose::default(),
            motion: Pose::still(),
            turn_rate: 0.0,
            push: 0.0,
            heading: -2.3,
            phase: 0.0,
            gait: 1.3,
            held: false,
            roll_angle: 0.0,
            roll_speed: 5.0,
            loudness: 0.7,
            wind: 0.0,
            blink_at: 2.0,
            twitch_at: 3.0,
            toys: Plaything::Yarn,
            toy: Plaything::Yarn,
            toy_time: 0.0,
            toy_show: 0.0,
        }
    }
}

impl Animator {
    pub fn finished(&self) -> bool {
        self.act.duration().map(|d| self.t >= d).unwrap_or(false)
    }

    pub fn play(&mut self, a: Act, restart: bool) {
        if a == self.act && !restart {
            return;
        }
        match (self.act, a) {
            (Act::Run, Act::Idle) | (Act::Run, Act::Walk) | (Act::Roll, _) => self.motion.squash -= 2.6,
            (_, Act::Run) => self.motion.squash -= 1.6,
            (_, Act::Sit) | (_, Act::Sleep) => self.motion.squash -= 1.4,
            (_, Act::Meow) | (_, Act::Purr) => self.motion.squash += 1.8,
            (_, Act::BothPaws) => self.motion.squash += 2.4,
            (_, Act::Stretch) | (_, Act::Wake) => self.motion.squash += 1.0,
            _ => {}
        }
        self.act = a;
        self.t = 0.0;
        if a == Act::Play {
            self.toy = self.toys.pick();
        }
        if a == Act::Roll {
            self.roll_angle = 0.0;
        }
    }

    pub fn snap(&mut self) {
        self.pose = self.target();
        self.motion = Pose::still();
    }

    #[allow(dead_code)]
    pub fn seek(&mut self, x: f32) {
        self.t = x;
        self.toy_time = x;
        self.toy_show = if self.act == Act::Play { 1.0 } else { 0.0 };
        self.time = x;
        self.phase = x * self.gait;
        self.roll_angle = x * self.roll_speed;
        self.wind = match self.act {
            Act::Run => 1.0,
            Act::Walk => 0.45,
            _ => 0.0,
        };
        self.snap();
    }

    pub fn step(&mut self, dt: f32) {
        self.time += dt;
        let wind_target = match self.act {
            Act::Run => 1.0,
            Act::Walk | Act::Drag => 0.45,
            Act::Fall => 0.7,
            _ => 0.0,
        };
        self.wind += (wind_target - self.wind) * (1.0 - (-7.0 * dt).exp());

        if self.held
            && matches!(self.act, Act::LeftPaw | Act::RightPaw | Act::BothPaws)
            && self.t > 0.16
        {
            self.t = 0.16;
        } else {
            self.t += dt;
        }
        if let Some(d) = self.act.duration() {
            if self.t > d {
                self.t = d;
            }
        }
        if self.act == Act::Play {
            self.toy_time = self.t;
        }
        let show_target = if self.act == Act::Play { 1.0 } else { 0.0 };
        let show_rate = if self.act == Act::Play { 9.0 } else { 16.0 };
        self.toy_show += (show_target - self.toy_show) * (1.0 - (-show_rate * dt).exp());

        self.phase = frac(self.phase + self.gait * dt);
        if self.act == Act::Roll {
            self.roll_angle += self.roll_speed * dt;
        }
        let mut rng = rand::thread_rng();
        if self.time > self.blink_at + 0.16 {
            self.blink_at = self.time + rng.gen_range(1.8..4.5);
        }
        if self.time > self.twitch_at + 0.25 {
            self.twitch_at = self.time + rng.gen_range(2.5..6.0);
        }
        let rate = match self.act {
            Act::LeftPaw | Act::RightPaw | Act::BothPaws => 46.0,
            Act::Walk | Act::Run | Act::Drag | Act::Roll => 34.0,
            Act::Sleep | Act::Sit | Act::Loading => 11.0,
            Act::Play => 24.0,
            _ => 19.0,
        };
        if self.act != Act::Roll && self.pose.roll_y.abs() > PI {
            self.pose.roll_y = wrap_angle(self.pose.roll_y);
            self.motion.roll_y = 0.0;
        }
        let goal = self.target();
        let keep_roll = self.act == Act::Roll;
        Pose::spring(&mut self.pose, &mut self.motion, &goal, rate, dt.min(0.05));
        if keep_roll {
            self.pose.roll_y = goal.roll_y;
            self.motion.roll_y = 0.0;
        }
        self.pose.squash = self.pose.squash.clamp(-0.22, 0.2);
        self.pose.eye_open = clamp01(self.pose.eye_open);
        self.pose.mouth = self.pose.mouth.max(0.0);
        self.pose.tuck = clamp01(self.pose.tuck);
        self.pose.ear_back = self.pose.ear_back.clamp(-0.15, 1.0);
        if self.act != Act::Roll {
            self.pose.tail_up = self.pose.tail_up.max(-0.35);
            self.pose.tail_curl = self.pose.tail_curl.max(-0.12);
        }
    }

    pub fn eyes(&self) -> EyeMode {
        match self.act {
            Act::Sleep => {
                if self.t > 0.8 {
                    EyeMode::Closed
                } else {
                    EyeMode::Open
                }
            }
            Act::Purr | Act::Meow => EyeMode::Happy,
            Act::Play => {
                if self.toy.happy(self.t) {
                    EyeMode::Happy
                } else {
                    EyeMode::Open
                }
            }
            Act::Fall => EyeMode::Dizzy,
            Act::Wake => {
                if self.t < 0.55 {
                    EyeMode::Closed
                } else {
                    EyeMode::Open
                }
            }
            Act::Stretch => {
                if self.t > 0.35 && self.t < 0.95 {
                    EyeMode::Closed
                } else {
                    EyeMode::Open
                }
            }
            _ => EyeMode::Open,
        }
    }

    pub fn spin(&self) -> f32 {
        match self.act {
            Act::Purr => smooth(self.t / 2.0) * 2.0 * PI,
            Act::Fall => smooth(self.t / 0.8) * 4.0 * PI,
            _ => 0.0,
        }
    }

    fn view_side(&self) -> f32 {
        if self.heading.cos() <= 0.0 {
            1.0
        } else {
            -1.0
        }
    }

    fn foot(p: f32, amp: f32, lift: f32) -> V3 {
        let p = frac(p);
        if p < 0.55 {
            V3::new(amp * (1.0 - 2.0 * p / 0.55), 0.0, 0.0)
        } else {
            let q = (p - 0.55) / 0.45;
            V3::new(amp * (-1.0 + 2.0 * smooth(q)), 0.0, lift * (PI * q).sin())
        }
    }

    fn target(&self) -> Pose {
        let mut p = Pose::default();
        let breathe = (self.time * 2.4).sin();
        match self.act {
            Act::Idle | Act::Purr | Act::Meow | Act::LeftPaw | Act::RightPaw | Act::BothPaws => {
                p.head.z += breathe * 0.7;
                p.chest.z += breathe * 0.4;
                p.tail_up += (self.time * 1.7).sin() * 0.14;
                p.tail_curl += (self.time * 1.7 - 0.9).sin() * 0.1;
                p.tail_side = (self.time * 1.1).sin() * 0.3;
            }
            Act::Walk => self.walk(&mut p),
            Act::Run => self.run(&mut p),
            Act::Sit => self.sit(&mut p),
            Act::Play => self.toy.apply_pose(&mut p, self.t),
            Act::Loading => {
                self.sit(&mut p);
                p.head_roll = (self.time * 2.6).sin() * 0.2;
                p.head.y = -(self.time * 2.6).sin() * 2.5;
            }
            Act::Sleep => {
                if self.t < 0.45 {
                    self.sit(&mut p);
                } else {
                    self.loaf(&mut p);
                }
            }
            Act::Wake => {
                if self.t < 0.12 {
                    self.loaf(&mut p);
                } else if self.t < 0.65 {
                    self.bow(&mut p);
                }
            }
            Act::Stretch => {
                if self.t < 1.1 {
                    self.bow(&mut p);
                    p.tail_up += (self.time * 6.0).sin() * 0.1;
                }
            }
            Act::Drag => {
                self.walk(&mut p);
                let hl = p.hl;
                let hr = p.hr;
                self.bow(&mut p);
                p.hl = hl;
                p.hr = hr;
                p.hip = V3::new(-13.0, 0.0, 35.0);
                p.chest = V3::new(15.0, 0.0, 24.0);
                p.head = V3::new(25.0, 0.0, 41.0);
                p.fl = V3::new(32.0, 5.0, 7.0);
                p.fr = V3::new(32.0, -5.0, 7.0);
            }
            Act::Roll => {
                p.hip = V3::new(-6.0, 0.0, 21.0);
                p.chest = V3::new(6.0, 0.0, 23.0);
                p.head = V3::new(9.0, 0.0, 27.0);
                p.hip_r = 18.5;
                p.chest_r = 18.0;
                p.fl = V3::new(12.0, 5.0, 11.0);
                p.fr = V3::new(12.0, -5.0, 11.0);
                p.hl = V3::new(3.0, 7.0, 7.0);
                p.hr = V3::new(3.0, -7.0, 7.0);
                p.head_pitch = -0.7;
                p.ear_back = 0.8;
                p.tuck = 1.0;
                p.tail_base = V3::new(-13.0, 0.0, -4.0);
                p.tail_up = -1.2;
                p.tail_curl = 0.62;
                p.tail_wave = 0.0;
                p.roll_y = self.roll_angle;
            }
            Act::Fall => {
                p.tail_up = 0.5;
                if self.t < 0.8 {
                    self.run(&mut p);
                    p.head.z += 4.0;
                } else if self.t < 2.15 {
                    let k = (self.time * 9.0).sin() * 1.5;
                    p.roll_x = PI * 0.9;
                    p.lift = 2.0;
                    p.hip = V3::new(-16.0, 0.0, 33.0);
                    p.chest = V3::new(12.0, 0.0, 34.0);
                    p.head = V3::new(34.0, 0.0, 37.0);
                    p.head_pitch = -0.85;
                    p.head_yaw = 0.35 * self.view_side();
                    p.fl = V3::new(14.0 + k, 8.0, 1.0);
                    p.fr = V3::new(10.0 - k, -8.0, 1.0);
                    p.hl = V3::new(-20.0 - k, 8.0, 1.0);
                    p.hr = V3::new(-16.0 + k, -8.0, 1.0);
                    p.tail_up = 0.0;
                    p.tail_curl = 0.02;
                } else {
                    self.loaf(&mut p);
                    p.head.z += 8.0;
                }
            }
        }

        match self.act {
            Act::LeftPaw | Act::RightPaw | Act::BothPaws => {
                let both = self.act == Act::BothPaws;
                let hit = 0.07;
                if self.t < hit {
                    let up = V3::new(25.0, 0.0, 32.0);
                    p.squash = 0.07;
                    if both {
                        p.lift = 9.0;
                        p.fl = up + V3::new(4.0, 6.0, -6.0);
                        p.fr = up + V3::new(4.0, -6.0, -6.0);
                        p.chest.z += 6.0;
                        p.head += V3::new(0.0, 0.0, 5.0);
                    } else {
                        p.chest += V3::new(0.0, 0.0, 4.0);
                        p.head += V3::new(-2.0, 0.0, 4.0);
                        if self.act == Act::LeftPaw {
                            p.fl = up + V3::new(0.0, 7.0, 0.0);
                        } else {
                            p.fr = up + V3::new(0.0, -7.0, 0.0);
                        }
                    }
                } else if self.t < 0.3 {
                    p.chest = V3::new(16.0, 0.0, 26.0);
                    p.head = V3::new(28.0, 0.0, 45.0);
                    p.head_pitch = 0.05;
                    if both || self.act == Act::LeftPaw {
                        p.fl = V3::new(32.0, 4.0, 5.0);
                    }
                    if both || self.act == Act::RightPaw {
                        p.fr = V3::new(32.0, -4.0, 5.0);
                    }
                    p.tail_up = 1.5;
                    p.squash = if both { -0.12 } else { -0.07 };
                }
            }
            Act::Meow => {
                let k = smooth(self.t / 0.12) * (1.0 - smooth((self.t - 0.8) / 0.25));
                p.squash = 0.07 * k;
                p.head_pitch = 0.24 + 0.3 * k;
                p.head.z += 3.0 * k;
                p.mouth = k;
                p.ear_back = 0.35 * k;
            }
            Act::Purr => {
                p.head.y = (self.time * 40.0).sin() * 0.5;
                p.hip.y = -(self.time * 40.0).sin() * 0.5;
                p.head_pitch = 0.22;
                let f = self.phase;
                p.fl += Self::foot(f, 3.0, 4.0);
                p.hr += Self::foot(f, 3.0, 4.0);
                p.fr += Self::foot(f + 0.5, 3.0, 4.0);
                p.hl += Self::foot(f + 0.5, 3.0, 4.0);
            }
            _ => {}
        }

        let look = wrap_angle(-PI / 2.0 - self.heading);
        match self.act {
            Act::Sit | Act::Loading | Act::Sleep => {
                p.head_yaw = look.clamp(-0.5, 0.5);
                let vs = self.view_side();
                p.tail_side *= vs;
                p.tail_side_curl *= vs;
            }
            Act::Idle => {
                p.head_yaw = look.clamp(-0.25, 0.25);
            }
            _ => {}
        }
        if matches!(self.act, Act::Idle | Act::Walk | Act::Run) {
            let lean = self.push * 6.0;
            let bend = (self.turn_rate * 0.09).clamp(-1.0, 1.0);
            p.chest.x -= lean * 0.4;
            p.head.x -= lean;
            p.head.z -= lean.abs() * 0.3;
            p.hip.z -= (-lean).max(0.0) * 0.6;
            p.ear_back += self.push.max(0.0) * 0.5;
            p.tail_up -= self.push * 0.12;
            p.tail_side -= bend * 0.8;
            p.tail_side_curl -= bend * 0.05;
            p.head_yaw += bend * 0.35;
            p.head_roll -= bend * 0.16;
            p.head.y += bend * 3.0;
            p.hip.y -= bend * 2.0;
        }
        if matches!(
            self.act,
            Act::Idle | Act::Sit | Act::Walk | Act::Loading | Act::Play
        ) {
            if self.time > self.blink_at {
                p.eye_open = 0.0;
            }
            if self.time > self.twitch_at {
                p.ear_back += 0.3;
            }
        }
        p
    }

    fn walk(&self, p: &mut Pose) {
        let a = 11.0;
        let w = self.phase * 2.0 * PI;
        p.fl += Self::foot(self.phase, a, 8.0);
        p.hr += Self::foot(self.phase + 0.08, a, 7.0);
        p.fr += Self::foot(self.phase + 0.5, a, 8.0);
        p.hl += Self::foot(self.phase + 0.58, a, 7.0);
        let bob = (w * 2.0).sin() * 1.6;
        p.hip.z += bob;
        p.chest.z -= bob * 0.6;
        p.head.z -= bob * 0.5;
        p.head.x += (w * 2.0 + 0.6).sin() * 0.9;
        p.hip.y = w.sin() * 1.2;
        p.chest.y = -w.sin() * 1.0;
        p.tail_up = 0.95 + (w * 2.0).sin() * 0.07;
        p.tail_side = w.sin() * 0.32;
        p.tail_curl = 0.15;
        p.tail_wave = 0.14;
        p.squash = (w * 2.0 + 0.5).sin() * 0.022;
        p.head_roll = w.sin() * 0.045;
    }

    fn run(&self, p: &mut Pose) {
        let w = self.phase * 2.0 * PI;
        let s = w.sin();
        let c = w.cos();
        p.hip = V3::new(-18.0 - s * 4.0, 0.0, 29.0 + c * 4.0);
        p.chest = V3::new(12.0 + s * 4.0, 0.0, 30.0 - c * 3.0);
        p.head = V3::new(27.0 + s * 3.0, 0.0, 50.0 - c * 2.5);
        p.lift = s.max(0.0) * 7.0;
        p.fl = V3::new(14.0 + s * 20.0, 6.0, 5.0 + c.max(0.0) * 9.0);
        p.fr = V3::new(
            14.0 + (w - 0.5).sin() * 20.0,
            -6.0,
            5.0 + (w - 0.5).cos().max(0.0) * 9.0,
        );
        p.hl = V3::new(-17.0 - s * 19.0, 6.5, 5.0 + (-c).max(0.0) * 7.0);
        p.hr = V3::new(
            -17.0 - (w - 0.4).sin() * 19.0,
            -6.5,
            5.0 + (-(w - 0.4).cos()).max(0.0) * 7.0,
        );
        p.squash = s * 0.05;
        p.tail_up = 0.6 + c * 0.2;
        p.tail_curl = 0.07 + s * 0.05;
        p.tail_wave = 0.16;
        p.ear_back = 0.35;
        p.hip_r = 13.5;
        p.chest_r = 12.5;
    }

    fn sit(&self, p: &mut Pose) {
        let b = (self.time * 2.1).sin();
        p.hip = V3::new(-8.0, 0.0, 17.0);
        p.chest = V3::new(4.0, 0.0, 38.0 + b * 0.5);
        p.head = V3::new(9.0, 0.0, 63.0 + b * 0.8);
        p.hip_r = 18.5 + b * 0.2;
        p.chest_r = 14.5;
        p.fl = V3::new(12.0, 5.0, 5.0);
        p.fr = V3::new(12.0, -5.0, 5.0);
        p.hl = V3::new(5.0, 11.0, 5.0);
        p.hr = V3::new(5.0, -11.0, 5.0);
        p.tail_base = V3::new(-13.0, 0.0, -10.0);
        p.tail_up = -0.1;
        p.tail_curl = 0.07 + (self.time * 1.3).sin().max(0.0) * 0.09;
        p.tail_side = 0.85 + (self.time * 0.9).sin() * 0.12;
        p.tail_side_curl = 0.25 + (self.time * 0.9 - 0.8).sin() * 0.07;
        p.tail_wave = 0.0;
    }

    fn loaf(&self, p: &mut Pose) {
        let b = (self.time * 1.6).sin();
        p.hip = V3::new(-12.0, 0.0, 15.0 + b * 0.5);
        p.chest = V3::new(6.0, 0.0, 14.0);
        p.head = V3::new(17.0, 3.0, 20.0 + b * 0.5);
        p.hip_r = 16.0 + b * 0.5;
        p.chest_r = 14.0;
        p.fl = V3::new(14.0, 7.0, 5.0);
        p.fr = V3::new(14.0, -7.0, 5.0);
        p.hl = V3::new(-6.0, 11.0, 5.0);
        p.hr = V3::new(-6.0, -11.0, 5.0);
        p.head_pitch = 0.1;
        p.head_roll = 0.13;
        p.tail_base = V3::new(-13.0, 0.0, -9.0);
        p.tail_up = 0.0;
        p.tail_curl = 0.0;
        p.tail_side = 1.0;
        p.tail_side_curl = 0.42;
        p.tail_wave = 0.0;
    }

    fn bow(&self, p: &mut Pose) {
        p.hip = V3::new(-14.0, 0.0, 37.0);
        p.chest = V3::new(15.0, 0.0, 19.0);
        p.head = V3::new(24.0, 0.0, 34.0);
        p.head_pitch = 0.2;
        p.fl = V3::new(35.0, 6.0, 5.0);
        p.fr = V3::new(35.0, -6.0, 5.0);
        p.tail_up = 1.2;
        p.tail_curl = 0.1;
    }
}
