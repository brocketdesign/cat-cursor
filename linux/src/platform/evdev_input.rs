use std::fs;
use std::os::unix::fs::OpenOptionsExt;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::{Duration, Instant};

use evdev::{AbsoluteAxisType, Device, InputEventKind, Key, RelativeAxisType};

#[derive(Clone, Debug)]
pub struct SharedInput {
    pub x: f32,
    pub y: f32,
    pub left: bool,
    pub right: bool,
    pub other: bool,
    pub left_clicks: i32,
    pub right_clicks: i32,
    pub other_clicks: i32,
    pub scroll: f32,
    pub typed: bool,
    pub toggle_requested: bool,
    pub sync_requested: bool,
    pub travel_since_sync: f32,
    pub auto_rel_gain: f32,
    pub auto_abs_gain: f32,
    pub est_dx_rel: f32,
    pub est_dy_rel: f32,
    pub est_dx_abs: f32,
    pub est_dy_abs: f32,
    pub screen_w: f32,
    pub screen_h: f32,
    pub sensitivity: f32,
    pub devices_opened: usize,
    pub permission_error: bool,
}

impl Default for SharedInput {
    fn default() -> Self {
        Self {
            x: 960.0,
            y: 540.0,
            left: false,
            right: false,
            other: false,
            left_clicks: 0,
            right_clicks: 0,
            other_clicks: 0,
            scroll: 0.0,
            typed: false,
            toggle_requested: false,
            sync_requested: false,
            travel_since_sync: 0.0,
            auto_rel_gain: 1.0,
            auto_abs_gain: 1.0,
            est_dx_rel: 0.0,
            est_dy_rel: 0.0,
            est_dx_abs: 0.0,
            est_dy_abs: 0.0,
            screen_w: 1920.0,
            screen_h: 1080.0,
            sensitivity: 1.0,
            devices_opened: 0,
            permission_error: false,
        }
    }
}

pub fn spawn_evdev_reader(shared: Arc<Mutex<SharedInput>>) {
    let entries = match fs::read_dir("/dev/input") {
        Ok(e) => e,
        Err(err) => {
            log::error!("Cannot read /dev/input: {}", err);
            return;
        }
    };

    let mut paths: Vec<PathBuf> = entries
        .flatten()
        .map(|e| e.path())
        .filter(|p| {
            p.file_name()
                .and_then(|n| n.to_str())
                .map(|n| n.starts_with("event"))
                .unwrap_or(false)
        })
        .collect();
    paths.sort();

    let mut opened = 0usize;
    let mut perm_err = false;

    for path in paths {
        let mut dev = match Device::open(&path) {
            Ok(d) => d,
            Err(e) => {
                if e.kind() == std::io::ErrorKind::PermissionDenied {
                    perm_err = true;
                }
                continue;
            }
        };

        let has_rel = dev
            .supported_relative_axes()
            .map(|a| a.contains(RelativeAxisType::REL_X) && a.contains(RelativeAxisType::REL_Y))
            .unwrap_or(false);

        let has_mt_abs = dev
            .supported_absolute_axes()
            .map(|a| {
                a.contains(AbsoluteAxisType::ABS_MT_POSITION_X)
                    && a.contains(AbsoluteAxisType::ABS_MT_POSITION_Y)
            })
            .unwrap_or(false);

        let has_abs_xy = dev
            .supported_absolute_axes()
            .map(|a| a.contains(AbsoluteAxisType::ABS_X) && a.contains(AbsoluteAxisType::ABS_Y))
            .unwrap_or(false);

        let has_kbd = dev
            .supported_keys()
            .map(|k| k.contains(Key::KEY_C) && k.contains(Key::KEY_LEFTCTRL))
            .unwrap_or(false);

        let is_touchpad = has_mt_abs
            || (has_abs_xy
                && dev
                    .supported_keys()
                    .map(|k| k.contains(Key::BTN_TOUCH))
                    .unwrap_or(false));

        if !has_rel && !is_touchpad && !has_kbd {
            continue;
        }

        // Compute touchpad scaling factor if applicable (prefer physical resolution in units/mm)
        let mut abs_scale_x = 0.45_f32;
        let mut abs_scale_y = 0.45_f32;
        let mut has_mm_res = false;
        if is_touchpad {
            if let Ok(state) = dev.get_abs_state() {
                let ax = if has_mt_abs {
                    AbsoluteAxisType::ABS_MT_POSITION_X
                } else {
                    AbsoluteAxisType::ABS_X
                };
                let ay = if has_mt_abs {
                    AbsoluteAxisType::ABS_MT_POSITION_Y
                } else {
                    AbsoluteAxisType::ABS_Y
                };
                let res_x = state[ax.0 as usize].resolution;
                let res_y = state[ay.0 as usize].resolution;
                if res_x > 0 && res_y > 0 {
                    // Convert raw units to millimeters; adaptive velocity curve converts mm -> px
                    abs_scale_x = 1.0 / res_x as f32;
                    abs_scale_y = 1.0 / res_y as f32;
                    has_mm_res = true;
                } else {
                    let rx = (state[ax.0 as usize].maximum - state[ax.0 as usize].minimum).max(1) as f32;
                    let ry = (state[ay.0 as usize].maximum - state[ay.0 as usize].minimum).max(1) as f32;
                    if let Ok(s) = shared.lock() {
                        abs_scale_x = (s.screen_w / rx) * 1.15;
                        abs_scale_y = (s.screen_h / ry) * 1.15;
                    }
                }
            }
        }

        let dev_name = dev.name().unwrap_or("unknown").to_string();
        log::info!(
            "Opened input device {:?} ({}) [rel={} touchpad={} kbd={} mm_res={}]",
            path,
            dev_name,
            has_rel,
            is_touchpad,
            has_kbd,
            has_mm_res
        );
        opened += 1;

        let shared_clone = Arc::clone(&shared);
        let _ = fs::OpenOptions::new().read(true).custom_flags(0).open(&path);
        let _ = thread::Builder::new()
            .name(format!("evdev-{}", path.file_name().unwrap().to_string_lossy()))
            .spawn(move || {
                run_device_loop(
                    &mut dev,
                    shared_clone,
                    is_touchpad,
                    has_mt_abs,
                    has_mm_res,
                    abs_scale_x,
                    abs_scale_y,
                );
            });
    }

    if let Ok(mut s) = shared.lock() {
        s.devices_opened = opened;
        s.permission_error = perm_err && opened == 0;
    }
    if perm_err && opened == 0 {
        log::error!(
            "Permission denied opening /dev/input/event*. Add your user to the input group: sudo usermod -aG input $USER"
        );
    }
}

fn run_device_loop(
    dev: &mut Device,
    shared: Arc<Mutex<SharedInput>>,
    is_touchpad: bool,
    has_mt_abs: bool,
    has_mm_res: bool,
    abs_scale_x: f32,
    abs_scale_y: f32,
) {
    let mut ctrl = false;
    let mut alt = false;
    let mut shift = false;

    let mut touching = false;
    let mut last_tx: Option<i32> = None;
    let mut last_ty: Option<i32> = None;
    let mut cur_tx: Option<i32> = None;
    let mut cur_ty: Option<i32> = None;
    let mut active_slot: i32 = 0;

    let mut last_motion = Instant::now();
    let mut v_hist = [0.0_f32; 3];
    let mut v_idx = 0usize;

    loop {
        match dev.fetch_events() {
            Ok(events) => {
                let mut rel_dx = 0.0_f32;
                let mut rel_dy = 0.0_f32;
                let mut abs_dx = 0.0_f32;
                let mut abs_dy = 0.0_f32;
                let mut scroll = 0.0_f32;
                let mut left_down = None;
                let mut right_down = None;
                let mut mid_down = None;
                let mut left_clicks = 0;
                let mut right_clicks = 0;
                let mut other_clicks = 0;
                let mut typed = false;
                let mut toggle = false;
                let mut sync_req = false;

                for ev in events {
                    match ev.kind() {
                        InputEventKind::RelAxis(axis) => match axis {
                            RelativeAxisType::REL_X => rel_dx += ev.value() as f32,
                            RelativeAxisType::REL_Y => rel_dy += ev.value() as f32,
                            RelativeAxisType::REL_WHEEL => scroll += ev.value() as f32 * 6.0,
                            RelativeAxisType::REL_WHEEL_HI_RES => {
                                scroll += ev.value() as f32 / 120.0 * 6.0;
                            }
                            _ => {}
                        },
                        InputEventKind::AbsAxis(axis) if is_touchpad => match axis {
                            AbsoluteAxisType::ABS_MT_SLOT => {
                                active_slot = ev.value();
                            }
                            AbsoluteAxisType::ABS_MT_TRACKING_ID if active_slot == 0 => {
                                if ev.value() < 0 {
                                    touching = false;
                                    last_tx = None;
                                    last_ty = None;
                                    cur_tx = None;
                                    cur_ty = None;
                                } else {
                                    touching = true;
                                    last_tx = None;
                                    last_ty = None;
                                }
                            }
                            AbsoluteAxisType::ABS_MT_POSITION_X
                                if has_mt_abs && active_slot == 0 && touching =>
                            {
                                cur_tx = Some(ev.value());
                            }
                            AbsoluteAxisType::ABS_MT_POSITION_Y
                                if has_mt_abs && active_slot == 0 && touching =>
                            {
                                cur_ty = Some(ev.value());
                            }
                            AbsoluteAxisType::ABS_X if !has_mt_abs && touching => {
                                cur_tx = Some(ev.value());
                            }
                            AbsoluteAxisType::ABS_Y if !has_mt_abs && touching => {
                                cur_ty = Some(ev.value());
                            }
                            _ => {}
                        },
                        InputEventKind::Key(key) => {
                            let val = ev.value(); // 0 up, 1 down, 2 repeat
                            match key {
                                Key::BTN_LEFT => {
                                    if val == 1 {
                                        left_clicks += 1;
                                        left_down = Some(true);
                                    } else if val == 0 {
                                        left_down = Some(false);
                                    }
                                }
                                Key::BTN_RIGHT => {
                                    if val == 1 {
                                        right_clicks += 1;
                                        right_down = Some(true);
                                    } else if val == 0 {
                                        right_down = Some(false);
                                    }
                                }
                                Key::BTN_MIDDLE => {
                                    if val == 1 {
                                        other_clicks += 1;
                                        mid_down = Some(true);
                                    } else if val == 0 {
                                        mid_down = Some(false);
                                    }
                                }
                                Key::BTN_TOUCH if is_touchpad => {
                                    if val == 1 {
                                        touching = true;
                                        last_tx = None;
                                        last_ty = None;
                                    } else if val == 0 {
                                        touching = false;
                                        last_tx = None;
                                        last_ty = None;
                                        cur_tx = None;
                                        cur_ty = None;
                                    }
                                }
                                Key::KEY_LEFTCTRL | Key::KEY_RIGHTCTRL => ctrl = val > 0,
                                Key::KEY_LEFTALT | Key::KEY_RIGHTALT => alt = val > 0,
                                Key::KEY_LEFTSHIFT | Key::KEY_RIGHTSHIFT => shift = val > 0,
                                Key::KEY_C if val == 1 && ctrl && alt && shift => {
                                    toggle = true;
                                }
                                Key::KEY_S if val == 1 && ctrl && alt && shift => {
                                    sync_req = true;
                                }
                                _ => {
                                    if val == 1 {
                                        typed = true;
                                    }
                                }
                            }
                        }
                        InputEventKind::Synchronization(_) if is_touchpad => {
                            if touching {
                                if let (Some(nx), Some(ny)) = (cur_tx, cur_ty) {
                                    if let (Some(lx), Some(ly)) = (last_tx, last_ty) {
                                        abs_dx += (nx - lx) as f32 * abs_scale_x;
                                        abs_dy += (ny - ly) as f32 * abs_scale_y;
                                    }
                                    last_tx = Some(nx);
                                    last_ty = Some(ny);
                                }
                            }
                        }
                        _ => {}
                    }
                }

                // Apply libinput-matched adaptive acceleration curve (separated for self-calibration)
                let mut rel_step_x = 0.0_f32;
                let mut rel_step_y = 0.0_f32;
                let mut abs_step_x = 0.0_f32;
                let mut abs_step_y = 0.0_f32;
                if rel_dx != 0.0 || rel_dy != 0.0 {
                    let now = Instant::now();
                    let dt_ms = (now.duration_since(last_motion).as_secs_f32() * 1000.0).clamp(1.0, 40.0);
                    last_motion = now;
                    let v_inst = (rel_dx * rel_dx + rel_dy * rel_dy).sqrt() / dt_ms;
                    v_hist[v_idx] = v_inst;
                    v_idx = (v_idx + 1) % v_hist.len();
                    let v = (v_hist[0] + v_hist[1] + v_hist[2]) / 3.0;
                    let gain = if v < 0.35 {
                        0.55 + (v / 0.35) * 0.45
                    } else {
                        (1.0 + (v - 0.35) * 0.55).min(2.2)
                    };
                    rel_step_x = rel_dx * gain;
                    rel_step_y = rel_dy * gain;
                }
                if abs_dx != 0.0 || abs_dy != 0.0 {
                    if has_mm_res {
                        let now = Instant::now();
                        let dt_ms = (now.duration_since(last_motion).as_secs_f32() * 1000.0).clamp(1.0, 40.0);
                        last_motion = now;
                        let v_mm = (abs_dx * abs_dx + abs_dy * abs_dy).sqrt() / dt_ms;
                        v_hist[v_idx] = v_mm;
                        v_idx = (v_idx + 1) % v_hist.len();
                        let v = (v_hist[0] + v_hist[1] + v_hist[2]) / 3.0;
                        let gain = if v < 0.08 {
                            0.6 + (v / 0.08) * 0.4
                        } else {
                            (1.0 + (v - 0.08) * 2.5).min(2.4)
                        };
                        abs_step_x = abs_dx * 5.5 * gain;
                        abs_step_y = abs_dy * 5.5 * gain;
                    } else {
                        abs_step_x = abs_dx;
                        abs_step_y = abs_dy;
                    }
                }

                let has_move = rel_step_x != 0.0 || rel_step_y != 0.0 || abs_step_x != 0.0 || abs_step_y != 0.0;
                if has_move
                    || scroll != 0.0
                    || left_down.is_some()
                    || right_down.is_some()
                    || mid_down.is_some()
                    || left_clicks > 0
                    || right_clicks > 0
                    || other_clicks > 0
                    || typed
                    || toggle
                    || sync_req
                {
                    if let Ok(mut s) = shared.lock() {
                        let sens = s.sensitivity.max(0.1);
                        let drx = rel_step_x * s.auto_rel_gain * sens;
                        let dry = rel_step_y * s.auto_rel_gain * sens;
                        let dax = abs_step_x * s.auto_abs_gain * sens;
                        let day = abs_step_y * s.auto_abs_gain * sens;
                        let step_x = drx + dax;
                        let step_y = dry + day;
                        s.est_dx_rel += drx;
                        s.est_dy_rel += dry;
                        s.est_dx_abs += dax;
                        s.est_dy_abs += day;
                        s.x = (s.x + step_x).clamp(0.0, s.screen_w);
                        s.y = (s.y + step_y).clamp(0.0, s.screen_h);
                        s.travel_since_sync += (step_x * step_x + step_y * step_y).sqrt();
                        if let Some(l) = left_down {
                            s.left = l;
                        }
                        if let Some(r) = right_down {
                            s.right = r;
                        }
                        if let Some(m) = mid_down {
                            s.other = m;
                        }
                        s.left_clicks += left_clicks;
                        s.right_clicks += right_clicks;
                        s.other_clicks += other_clicks;
                        s.scroll += scroll;
                        if typed {
                            s.typed = true;
                        }
                        if toggle {
                            s.toggle_requested = true;
                        }
                        if sync_req {
                            s.sync_requested = true;
                        }
                    }
                }
            }
            Err(_) => {
                thread::sleep(Duration::from_millis(50));
            }
        }
    }
}
