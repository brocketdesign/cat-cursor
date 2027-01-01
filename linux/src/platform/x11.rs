use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use x11rb::connection::Connection;
use x11rb::protocol::shape::{self, SO};
use x11rb::protocol::xfixes::{self};
use x11rb::protocol::xproto::{
    self, ColormapAlloc, ConnectionExt, CreateWindowAux, EventMask, VisualClass, WindowClass,
};
use x11rb::xcb_ffi::XCBConnection;

use crate::effects::{draw_cat_effects, FxBuilder, PowerSystem, YarnBall};
use crate::follower::{Follower, MouseSample};
use crate::math::V2;
use crate::model::Model;
use crate::platform::wayland::AppEvent;
use crate::renderer::GpuRenderer;
use crate::rig::{build_rig, CANVAS_H, CANVAS_W, ORIGIN_U};
use crate::sounds::SoundEngine;

struct CursorGuard {
    conn: XCBConnection,
    win: u32,
    hidden: bool,
}

impl Drop for CursorGuard {
    fn drop(&mut self) {
        if self.hidden {
            let _ = xfixes::show_cursor(&self.conn, self.win);
            let _ = self.conn.flush();
        }
    }
}

pub fn run_x11(
    model: Arc<Mutex<Model>>,
    events_rx: std::sync::mpsc::Receiver<AppEvent>,
    running: Arc<AtomicBool>,
    duration_secs: Option<f64>,
) -> Result<(), String> {
    let (conn, screen_num) =
        XCBConnection::connect(None).map_err(|e| format!("X11 connect failed: {}", e))?;
    let screen = &conn.setup().roots[screen_num];
    let root = screen.root;
    let width = screen.width_in_pixels as u32;
    let height = screen.height_in_pixels as u32;

    // Find a 32-bit ARGB TrueColor visual
    let visual = screen
        .allowed_depths
        .iter()
        .find(|d| d.depth == 32)
        .and_then(|d| d.visuals.iter().find(|v| v.class == VisualClass::TRUE_COLOR))
        .map(|v| v.visual_id)
        .ok_or("No 32-bit ARGB visual found on X11")?;

    let colormap = conn.generate_id().map_err(|e| e.to_string())?;
    conn.create_colormap(ColormapAlloc::NONE, colormap, root, visual)
        .map_err(|e| e.to_string())?;

    let win = conn.generate_id().map_err(|e| e.to_string())?;
    let aux = CreateWindowAux::new()
        .background_pixel(0)
        .border_pixel(0)
        .colormap(colormap)
        .override_redirect(1)
        .event_mask(EventMask::EXPOSURE | EventMask::STRUCTURE_NOTIFY);
    conn.create_window(
        32,
        win,
        root,
        0,
        0,
        width as u16,
        height as u16,
        0,
        WindowClass::INPUT_OUTPUT,
        visual,
        &aux,
    )
    .map_err(|e| e.to_string())?;

    // Empty input shape so clicks pass straight through
    shape::rectangles(&conn, SO::SET, shape::SK::INPUT, xproto::ClipOrdering::UNSORTED, win, 0, 0, &[])
        .map_err(|e| format!("XShape failed: {}", e))?;
    conn.map_window(win).map_err(|e| e.to_string())?;
    conn.flush().map_err(|e| e.to_string())?;

    let _xfixes_ok = xfixes::query_version(&conn, 4, 0).is_ok();
    let companion = model.lock().unwrap().config.companion;
    let hide_ptr = model.lock().unwrap().config.hide_pointer && !companion;

    let (guard_conn, _) = XCBConnection::connect(None).map_err(|e| e.to_string())?;
    let mut cursor_guard = CursorGuard {
        conn: guard_conn,
        win: root,
        hidden: false,
    };
    if hide_ptr {
        if xfixes::hide_cursor(&cursor_guard.conn, root).is_ok() {
            let _ = cursor_guard.conn.flush();
            cursor_guard.hidden = true;
        }
    }

    // Create wgpu surface using Xlib/XCB raw handle
    use raw_window_handle::{RawDisplayHandle, RawWindowHandle, XcbDisplayHandle, XcbWindowHandle};
    use std::num::NonZeroU32;
    use std::ptr::NonNull;

    let xcb_conn = conn.get_raw_xcb_connection();
    let raw_display = RawDisplayHandle::Xcb(XcbDisplayHandle::new(
        NonNull::new(xcb_conn),
        screen_num as i32,
    ));
    let raw_window = RawWindowHandle::Xcb(XcbWindowHandle::new(
        NonZeroU32::new(win).ok_or("invalid X11 window id")?,
    ));

    let instance = wgpu::Instance::new(&wgpu::InstanceDescriptor {
        backends: wgpu::Backends::VULKAN | wgpu::Backends::GL,
        ..Default::default()
    });
    let surface = unsafe {
        instance
            .create_surface_unsafe(wgpu::SurfaceTargetUnsafe::RawHandle {
                raw_display_handle: raw_display,
                raw_window_handle: raw_window,
            })
            .map_err(|e| format!("X11 wgpu surface failed: {}", e))?
    };
    let adapter = pollster::block_on(instance.request_adapter(&wgpu::RequestAdapterOptions {
        power_preference: wgpu::PowerPreference::LowPower,
        compatible_surface: Some(&surface),
        force_fallback_adapter: false,
    }))
    .ok_or("No GPU adapter for X11")?;
    let (device, queue) = pollster::block_on(adapter.request_device(
        &wgpu::DeviceDescriptor {
            label: Some("cat-x11-dev"),
            required_features: wgpu::Features::empty(),
            required_limits: wgpu::Limits::default(),
            memory_hints: Default::default(),
        },
        None,
    ))
    .map_err(|e| e.to_string())?;

    let caps = surface.get_capabilities(&adapter);
    let alpha_mode = if caps.alpha_modes.contains(&wgpu::CompositeAlphaMode::PreMultiplied) {
        wgpu::CompositeAlphaMode::PreMultiplied
    } else {
        caps.alpha_modes[0]
    };
    let format = caps.formats.iter().copied().find(|f| !f.is_srgb()).unwrap_or(caps.formats[0]);
    let config = wgpu::SurfaceConfiguration {
        usage: wgpu::TextureUsages::RENDER_ATTACHMENT,
        format,
        width: width.max(1),
        height: height.max(1),
        present_mode: wgpu::PresentMode::Fifo,
        alpha_mode,
        view_formats: vec![],
        desired_maximum_frame_latency: 2,
    };
    surface.configure(&device, &config);

    let renderer = GpuRenderer::new(&device, format);
    let sounds = SoundEngine::new();
    let mut follower = Follower::default();
    let mut powers = PowerSystem::default();
    let mut yarn = YarnBall::default();
    let mut fx = FxBuilder::default();

    let mut prev_mask = 0u16;
    let start = Instant::now();
    let mut last_frame = Instant::now();

    while running.load(Ordering::Relaxed) {
        if let Some(dur) = duration_secs {
            if start.elapsed().as_secs_f64() >= dur {
                break;
            }
        }
        while let Ok(ev) = events_rx.try_recv() {
            match ev {
                AppEvent::Toggle => {
                    let mut m = model.lock().unwrap();
                    m.config.enabled = !m.config.enabled;
                    m.save_config();
                }
                AppEvent::TossYarn => {
                    if yarn.present {
                        yarn.remove();
                    } else {
                        yarn.toss(V2::new(width as f32 * 0.5, height as f32 * 0.5));
                    }
                }
                AppEvent::SyncCursor => {} // X11 queries exact pointer every frame
                AppEvent::Quit => running.store(false, Ordering::Relaxed),
            }
        }

        let ptr = conn.query_pointer(root).ok().and_then(|c| c.reply().ok());
        let (px, py, mask) = if let Some(p) = ptr {
            (p.root_x as f32, p.root_y as f32, p.mask.bits())
        } else {
            (width as f32 * 0.5, height as f32 * 0.5, prev_mask)
        };
        let left = (mask & (1 << 8)) != 0;
        let mid = (mask & (1 << 9)) != 0;
        let right = (mask & (1 << 10)) != 0;
        let prev_left = (prev_mask & (1 << 8)) != 0;
        let prev_mid = (prev_mask & (1 << 9)) != 0;
        let prev_right = (prev_mask & (1 << 10)) != 0;
        prev_mask = mask;

        let now = Instant::now();
        let dt = now.duration_since(last_frame).as_secs_f64().clamp(0.001, 0.05);
        last_frame = now;

        let (enabled, style, cfg_size, opacity, allow_sleep, toy, sound_on, sound_vol, look) = {
            let m = model.lock().unwrap();
            (
                m.config.enabled,
                m.current(),
                m.config.size,
                m.config.opacity,
                m.config.naps,
                m.config.toy,
                m.config.sounds,
                m.config.sound_volume,
                m.config.look,
            )
        };

        let sample = MouseSample {
            p: V2::new(px, height as f32 - py),
            left,
            right,
            other: mid,
            left_clicks: if left && !prev_left { 1 } else { 0 },
            right_clicks: if right && !prev_right { 1 } else { 0 },
            other_clicks: if mid && !prev_mid { 1 } else { 0 },
            ..Default::default()
        };

        let k = (cfg_size / 100.0).max(0.25);
        follower.size = k;
        follower.allow_sleep = allow_sleep;
        follower.toy = toy;
        if enabled {
            follower.step(dt, sample);
            if sound_on {
                if let Some(cue) = follower.cue {
                    sounds.play_cue(cue, style.animal, sound_vol);
                }
            }
        }
        let alpha = if enabled { opacity } else { 0.0 };
        let q = k * follower.shrink;
        let mut rig = build_rig(
            &follower.anim.pose,
            &style,
            follower.anim.heading + follower.anim.spin(),
            follower.anim.eyes(),
            -1.0,
            follower.anim.time,
            1.0,
            follower.anim.wind,
        );
        let quad_w = CANVAS_W * q;
        let quad_h = CANVAS_H * q;
        let screen_h = height as f32;
        rig.u.view[0] = q;
        rig.u.view[1] = quad_h;
        rig.u.quad = [
            follower.pos.x - ORIGIN_U.x * q,
            screen_h - (follower.pos.y - ORIGIN_U.y * q + quad_h),
            quad_w,
            quad_h,
        ];
        rig.u.screen = [width as f32, screen_h, alpha, 0.0];

        powers.step(dt as f32, &style, &follower, &rig, q, screen_h, alpha);
        yarn.step(dt as f32, V2::new(px, py), width as f32, screen_h);
        fx.clear();
        if alpha > 0.01 {
            powers.draw(&mut fx, &style, alpha);
            draw_cat_effects(&mut fx, &follower, &rig, &style, look, q, screen_h, alpha);
        }
        yarn.draw(&mut fx, look);

        if let Ok(frame) = surface.get_current_texture() {
            let view = frame.texture.create_view(&Default::default());
            renderer.render_frame(&device, &queue, &view, width, height, &rig.u, &rig.prims, &fx.verts);
            frame.present();
        }
        let frame_dur = now.elapsed();
        if frame_dur < Duration::from_millis(16) {
            std::thread::sleep(Duration::from_millis(16) - frame_dur);
        }
    }

    drop(cursor_guard);
    Ok(())
}
