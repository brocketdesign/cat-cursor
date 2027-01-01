use std::ptr::NonNull;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use raw_window_handle::{
    RawDisplayHandle, RawWindowHandle, WaylandDisplayHandle, WaylandWindowHandle,
};
use smithay_client_toolkit::{
    compositor::{CompositorHandler, CompositorState},
    delegate_compositor, delegate_layer, delegate_output, delegate_pointer, delegate_registry,
    delegate_seat,
    output::{OutputHandler, OutputState},
    registry::{ProvidesRegistryState, RegistryState},
    registry_handlers,
    seat::{
        pointer::{PointerEvent, PointerEventKind, PointerHandler},
        Capability, SeatHandler, SeatState,
    },
    shell::{
        wlr_layer::{
            Anchor, KeyboardInteractivity, Layer, LayerShell, LayerShellHandler, LayerSurface,
            LayerSurfaceConfigure,
        },
        WaylandSurface,
    },
};
use wayland_client::{
    globals::registry_queue_init,
    protocol::{wl_output, wl_pointer, wl_seat, wl_surface},
    Connection, Proxy, QueueHandle,
};

use crate::effects::{draw_cat_effects, FxBuilder, PowerSystem, YarnBall};
use crate::follower::{Follower, MouseSample};
use crate::math::V2;
use crate::model::Model;
use crate::platform::evdev_input::{spawn_evdev_reader, SharedInput};
use crate::renderer::GpuRenderer;
use crate::rig::{build_rig, CANVAS_H, CANVAS_W, ORIGIN_U};
use crate::sounds::SoundEngine;

pub enum AppEvent {
    Toggle,
    SyncCursor,
    TossYarn,
    Quit,
}

struct WaylandApp {
    registry_state: RegistryState,
    output_state: OutputState,
    seat_state: SeatState,
    pointer: Option<wl_pointer::WlPointer>,
    synced_pos: Option<(f32, f32)>,
    width: u32,
    height: u32,
    configured: bool,
    exit: bool,
}

impl CompositorHandler for WaylandApp {
    fn scale_factor_changed(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _surface: &wl_surface::WlSurface,
        _new_factor: i32,
    ) {
    }
    fn transform_changed(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _surface: &wl_surface::WlSurface,
        _new_transform: wl_output::Transform,
    ) {
    }
    fn frame(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _surface: &wl_surface::WlSurface,
        _time: u32,
    ) {
    }
    fn surface_enter(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _surface: &wl_surface::WlSurface,
        _output: &wl_output::WlOutput,
    ) {
    }
    fn surface_leave(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _surface: &wl_surface::WlSurface,
        _output: &wl_output::WlOutput,
    ) {
    }
}

impl OutputHandler for WaylandApp {
    fn output_state(&mut self) -> &mut OutputState {
        &mut self.output_state
    }
    fn new_output(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _output: wl_output::WlOutput,
    ) {
    }
    fn update_output(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _output: wl_output::WlOutput,
    ) {
    }
    fn output_destroyed(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _output: wl_output::WlOutput,
    ) {
    }
}

impl LayerShellHandler for WaylandApp {
    fn closed(&mut self, _conn: &Connection, _qh: &QueueHandle<Self>, _layer: &LayerSurface) {
        self.exit = true;
    }

    fn configure(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _layer: &LayerSurface,
        configure: LayerSurfaceConfigure,
        _serial: u32,
    ) {
        if configure.new_size.0 > 0 {
            self.width = configure.new_size.0;
        }
        if configure.new_size.1 > 0 {
            self.height = configure.new_size.1;
        }
        self.configured = true;
    }
}

impl SeatHandler for WaylandApp {
    fn seat_state(&mut self) -> &mut SeatState {
        &mut self.seat_state
    }
    fn new_seat(&mut self, _conn: &Connection, _qh: &QueueHandle<Self>, _seat: wl_seat::WlSeat) {}
    fn new_capability(
        &mut self,
        _conn: &Connection,
        qh: &QueueHandle<Self>,
        seat: wl_seat::WlSeat,
        capability: Capability,
    ) {
        if capability == Capability::Pointer && self.pointer.is_none() {
            if let Ok(ptr) = self.seat_state.get_pointer(qh, &seat) {
                self.pointer = Some(ptr);
            }
        }
    }
    fn remove_capability(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _seat: wl_seat::WlSeat,
        capability: Capability,
    ) {
        if capability == Capability::Pointer {
            if let Some(p) = self.pointer.take() {
                p.release();
            }
        }
    }
    fn remove_seat(&mut self, _conn: &Connection, _qh: &QueueHandle<Self>, _seat: wl_seat::WlSeat) {}
}

impl PointerHandler for WaylandApp {
    fn pointer_frame(
        &mut self,
        _conn: &Connection,
        _qh: &QueueHandle<Self>,
        _pointer: &wl_pointer::WlPointer,
        events: &[PointerEvent],
    ) {
        for ev in events {
            match ev.kind {
                PointerEventKind::Enter { .. } | PointerEventKind::Motion { .. } => {
                    self.synced_pos = Some((ev.position.0 as f32, ev.position.1 as f32));
                }
                _ => {}
            }
        }
    }
}

impl ProvidesRegistryState for WaylandApp {
    fn registry(&mut self) -> &mut RegistryState {
        &mut self.registry_state
    }
    registry_handlers![OutputState, SeatState];
}

delegate_compositor!(WaylandApp);
delegate_output!(WaylandApp);
delegate_seat!(WaylandApp);
delegate_pointer!(WaylandApp);
delegate_layer!(WaylandApp);
delegate_registry!(WaylandApp);

pub fn run_wayland(
    model: Arc<Mutex<Model>>,
    events_rx: std::sync::mpsc::Receiver<AppEvent>,
    running: Arc<AtomicBool>,
    duration_secs: Option<f64>,
) -> Result<(), String> {
    let conn = Connection::connect_to_env().map_err(|e| format!("Wayland connect failed: {}", e))?;
    let (globals, mut event_queue) =
        registry_queue_init(&conn).map_err(|e| format!("Wayland registry init failed: {}", e))?;
    let qh = event_queue.handle();

    let compositor =
        CompositorState::bind(&globals, &qh).map_err(|e| format!("wl_compositor missing: {}", e))?;
    let layer_shell =
        LayerShell::bind(&globals, &qh).map_err(|e| format!("zwlr_layer_shell_v1 missing: {}", e))?;
    let output_state = OutputState::new(&globals, &qh);
    let seat_state = SeatState::new(&globals, &qh);
    let registry_state = RegistryState::new(&globals);

    let surface = compositor.create_surface(&qh);
    // Keep empty click-through region ready; on startup we briefly accept pointer to read exact wl_pointer::Enter position.
    let empty_region = smithay_client_toolkit::compositor::Region::new(&compositor)
        .map_err(|e| format!("wl_region failed: {}", e))?;

    let layer = layer_shell.create_layer_surface(
        &qh,
        surface.clone(),
        Layer::Overlay,
        Some("cat-cursor"),
        None,
    );
    layer.set_anchor(Anchor::TOP | Anchor::BOTTOM | Anchor::LEFT | Anchor::RIGHT);
    layer.set_exclusive_zone(-1);
    layer.set_keyboard_interactivity(KeyboardInteractivity::None);
    layer.set_size(0, 0);
    layer.commit();

    let mut app = WaylandApp {
        registry_state,
        output_state,
        seat_state,
        pointer: None,
        synced_pos: None,
        width: 1920,
        height: 1080,
        configured: false,
        exit: false,
    };

    for _ in 0..10 {
        event_queue
            .roundtrip(&mut app)
            .map_err(|e| format!("Wayland roundtrip failed: {}", e))?;
        if app.configured {
            break;
        }
    }

    let mut sync_active = true;
    let mut sync_started = Instant::now();
    let mut sync_armed = false;
    let mut initial_sync_done = false;
    let mut last_sync_time = Instant::now();
    let mut last_sync_pos: Option<(f32, f32)> = None;

    // Create wgpu surface targeting the Wayland layer surface
    let raw_display = RawDisplayHandle::Wayland(WaylandDisplayHandle::new(
        NonNull::new(conn.backend().display_ptr() as *mut _).ok_or("null wl_display")?,
    ));
    let raw_window = RawWindowHandle::Wayland(WaylandWindowHandle::new(
        NonNull::new(surface.id().as_ptr() as *mut _).ok_or("null wl_surface")?,
    ));

    let instance = wgpu::Instance::new(&wgpu::InstanceDescriptor {
        backends: wgpu::Backends::VULKAN | wgpu::Backends::GL,
        ..Default::default()
    });
    let wgpu_surface = unsafe {
        instance
            .create_surface_unsafe(wgpu::SurfaceTargetUnsafe::RawHandle {
                raw_display_handle: raw_display,
                raw_window_handle: raw_window,
            })
            .map_err(|e| format!("create_surface failed: {}", e))?
    };

    let adapter = pollster::block_on(instance.request_adapter(&wgpu::RequestAdapterOptions {
        power_preference: wgpu::PowerPreference::LowPower,
        compatible_surface: Some(&wgpu_surface),
        force_fallback_adapter: false,
    }))
    .ok_or("No compatible GPU adapter for Wayland surface")?;

    let (device, queue) = pollster::block_on(adapter.request_device(
        &wgpu::DeviceDescriptor {
            label: Some("cat-wayland-dev"),
            required_features: wgpu::Features::empty(),
            required_limits: wgpu::Limits::default(),
            memory_hints: Default::default(),
        },
        None,
    ))
    .map_err(|e| format!("request_device failed: {}", e))?;

    let caps = wgpu_surface.get_capabilities(&adapter);
    let alpha_mode = if caps.alpha_modes.contains(&wgpu::CompositeAlphaMode::PreMultiplied) {
        wgpu::CompositeAlphaMode::PreMultiplied
    } else if caps.alpha_modes.contains(&wgpu::CompositeAlphaMode::PostMultiplied) {
        wgpu::CompositeAlphaMode::PostMultiplied
    } else {
        caps.alpha_modes[0]
    };
    let format = caps
        .formats
        .iter()
        .copied()
        .find(|f| !f.is_srgb())
        .unwrap_or(caps.formats[0]);

    let mut config = wgpu::SurfaceConfiguration {
        usage: wgpu::TextureUsages::RENDER_ATTACHMENT,
        format,
        width: app.width.max(1),
        height: app.height.max(1),
        present_mode: wgpu::PresentMode::Fifo,
        alpha_mode,
        view_formats: vec![],
        desired_maximum_frame_latency: 2,
    };
    wgpu_surface.configure(&device, &config);
    log::info!(
        "Wayland overlay ready: {}x{} format={:?} alpha={:?}",
        config.width,
        config.height,
        format,
        alpha_mode
    );

    let renderer = GpuRenderer::new(&device, format);
    let sounds = SoundEngine::new();

    // Global input via evdev
    let shared_input = Arc::new(Mutex::new(SharedInput {
        x: app.width as f32 * 0.5,
        y: app.height as f32 * 0.5,
        screen_w: app.width as f32,
        screen_h: app.height as f32,
        sensitivity: model.lock().unwrap().config.sensitivity,
        ..Default::default()
    }));
    spawn_evdev_reader(Arc::clone(&shared_input));

    let mut follower = Follower::default();
    follower.jump(V2::new(app.width as f32 * 0.5, app.height as f32 * 0.5));
    let mut powers = PowerSystem::default();
    let mut yarn = YarnBall::default();
    let mut fx = FxBuilder::default();

    let start = Instant::now();
    let mut last_frame = Instant::now();
    let mut last_reload = Instant::now();
    let mut fade = 1.0_f32;
    let mut typing_hidden = false;

    while running.load(Ordering::Relaxed) && !app.exit {
        if let Some(dur) = duration_secs {
            if start.elapsed().as_secs_f64() >= dur {
                break;
            }
        }

        let _ = conn.flush();
        if let Some(guard) = event_queue.prepare_read() {
            let _ = guard.read();
        }
        let _ = event_queue.dispatch_pending(&mut app);

        // Handle wl_pointer::Enter exact position sync + automatic gain self-calibration
        if let Some((sx, sy)) = app.synced_pos.take() {
            let sx = sx.clamp(0.0, config.width as f32);
            let sy = sy.clamp(0.0, config.height as f32);
            if let Ok(mut s) = shared_input.lock() {
                let away_from_edge = sx > 8.0
                    && sy > 8.0
                    && sx < config.width as f32 - 8.0
                    && sy < config.height as f32 - 8.0;
                if let Some((ox, oy)) = last_sync_pos {
                    let real_dist = ((sx - ox).powi(2) + (sy - oy).powi(2)).sqrt();
                    let est_rel_dist = (s.est_dx_rel.powi(2) + s.est_dy_rel.powi(2)).sqrt();
                    let est_abs_dist = (s.est_dx_abs.powi(2) + s.est_dy_abs.powi(2)).sqrt();
                    if away_from_edge && real_dist > 40.0 {
                        if est_rel_dist > 15.0 && est_abs_dist < 5.0 {
                            let ratio = (real_dist / est_rel_dist).clamp(0.25, 4.0);
                            s.auto_rel_gain =
                                (s.auto_rel_gain * 0.6 + (s.auto_rel_gain * ratio) * 0.4).clamp(0.2, 4.0);
                            log::debug!("Auto-calibrated mouse gain: {:.3}", s.auto_rel_gain);
                        } else if est_abs_dist > 15.0 && est_rel_dist < 5.0 {
                            let ratio = (real_dist / est_abs_dist).clamp(0.25, 4.0);
                            s.auto_abs_gain =
                                (s.auto_abs_gain * 0.6 + (s.auto_abs_gain * ratio) * 0.4).clamp(0.2, 4.0);
                            log::debug!("Auto-calibrated touchpad gain: {:.3}", s.auto_abs_gain);
                        }
                    }
                }
                s.x = sx;
                s.y = sy;
                s.travel_since_sync = 0.0;
                s.est_dx_rel = 0.0;
                s.est_dy_rel = 0.0;
                s.est_dx_abs = 0.0;
                s.est_dy_abs = 0.0;
            }
            last_sync_pos = Some((sx, sy));
            if !initial_sync_done {
                follower.jump(V2::new(sx, config.height as f32 - sy));
                initial_sync_done = true;
            }
            log::debug!("Synced cursor position via wl_pointer::Enter: ({:.1}, {:.1})", sx, sy);
            if sync_active {
                surface.set_input_region(Some(empty_region.wl_region()));
                surface.commit();
                let _ = conn.flush();
                sync_active = false;
                last_sync_time = Instant::now();
            }
        } else if sync_active && sync_armed {
            let timeout = if initial_sync_done { 35 } else { 150 };
            if sync_started.elapsed() > Duration::from_millis(timeout) {
                surface.set_input_region(Some(empty_region.wl_region()));
                surface.commit();
                let _ = conn.flush();
                sync_active = false;
                initial_sync_done = true;
                last_sync_time = Instant::now();
            }
        }

        if app.width != config.width || app.height != config.height {
            config.width = app.width.max(1);
            config.height = app.height.max(1);
            wgpu_surface.configure(&device, &config);
            if let Ok(mut s) = shared_input.lock() {
                s.screen_w = config.width as f32;
                s.screen_h = config.height as f32;
            }
        }

        while let Ok(ev) = events_rx.try_recv() {
            match ev {
                AppEvent::Toggle => {
                    let mut m = model.lock().unwrap();
                    m.config.enabled = !m.config.enabled;
                    m.save_config();
                }
                AppEvent::SyncCursor => {
                    if !sync_active {
                        surface.set_input_region(None);
                        surface.commit();
                        let _ = conn.flush();
                        sync_active = true;
                        sync_started = Instant::now();
                    }
                }
                AppEvent::TossYarn => {
                    let p = if let Ok(s) = shared_input.lock() {
                        V2::new(s.x, s.y)
                    } else {
                        V2::new(config.width as f32 * 0.5, config.height as f32 * 0.5)
                    };
                    if yarn.present {
                        yarn.remove();
                    } else {
                        yarn.toss(p);
                    }
                }
                AppEvent::Quit => {
                    running.store(false, Ordering::Relaxed);
                }
            }
        }

        if last_reload.elapsed() > Duration::from_millis(500) {
            last_reload = Instant::now();
            if let Ok(mut m) = model.lock() {
                if m.reload_if_changed() {
                    if let Ok(mut s) = shared_input.lock() {
                        s.sensitivity = m.config.sensitivity;
                    }
                }
            }
        }

        let now = Instant::now();
        let dt = now.duration_since(last_frame).as_secs_f64().clamp(0.001, 0.05);
        last_frame = now;

        let (enabled, style, cfg_size, opacity, allow_sleep, toy, sound_on, sound_vol, hide_typing, look) = {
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
                m.config.hide_typing,
                m.config.look,
            )
        };

        let sample = {
            let mut s = shared_input.lock().unwrap();
            if s.toggle_requested {
                s.toggle_requested = false;
                let mut m = model.lock().unwrap();
                m.config.enabled = !m.config.enabled;
                m.save_config();
            }
            if s.sync_requested {
                s.sync_requested = false;
                if !sync_active {
                    surface.set_input_region(None);
                    surface.commit();
                    let _ = conn.flush();
                    sync_active = true;
                    sync_started = Instant::now();
                }
            } else if !sync_active
                && s.travel_since_sync > 25.0
                && follower.idle > 0.22
                && !s.left
                && !s.right
                && !s.other
                && last_sync_time.elapsed() > Duration::from_millis(600)
            {
                surface.set_input_region(None);
                surface.commit();
                let _ = conn.flush();
                sync_active = true;
                sync_started = Instant::now();
            }
            let ptr_y_up = V2::new(s.x, config.height as f32 - s.y);
            let m = MouseSample {
                p: ptr_y_up,
                left: s.left,
                right: s.right,
                other: s.other,
                left_clicks: s.left_clicks,
                right_clicks: s.right_clicks,
                other_clicks: s.other_clicks,
                scroll: s.scroll,
                volume: None,
                busy: false,
                small: false,
                typed: s.typed,
            };
            s.left_clicks = 0;
            s.right_clicks = 0;
            s.other_clicks = 0;
            s.scroll = 0.0;
            s.typed = false;
            (m, V2::new(s.x, s.y))
        };

        let k = (cfg_size / 100.0).max(0.25);
        follower.size = k;
        follower.allow_sleep = allow_sleep;
        follower.toy = toy;

        if enabled {
            follower.step(dt, sample.0);
            if sound_on {
                if let Some(cue) = follower.cue {
                    sounds.play_cue(cue, style.animal, sound_vol);
                }
            }
            if hide_typing && sample.0.typed && follower.idle > 0.3 {
                typing_hidden = true;
            }
            if follower.idle < 0.05 {
                typing_hidden = false;
            }
        }
        let target_fade = if enabled && !typing_hidden { 1.0 } else { 0.0 };
        fade += (target_fade - fade) * (1.0 - (-10.0 * dt as f32).exp());
        let alpha = fade * opacity;

        let q = k * follower.shrink;
        let mut rig = build_rig(
            &follower.anim.pose,
            &style,
            follower.anim.heading + follower.anim.spin(),
            follower.anim.eyes(),
            if follower.anim.act == crate::pose::Act::Loading {
                crate::math::frac(follower.anim.time * 1.1)
            } else {
                -1.0
            },
            follower.anim.time,
            1.0,
            follower.anim.wind,
        );

        let quad_w = CANVAS_W * q;
        let quad_h = CANVAS_H * q;
        let screen_h = config.height as f32;
        let origin_x = follower.pos.x - ORIGIN_U.x * q;
        // Convert bottom-left canvas anchor to top-left screen coords
        let origin_y = screen_h - (follower.pos.y - ORIGIN_U.y * q + quad_h);

        rig.u.view[0] = q;
        rig.u.view[1] = quad_h;
        rig.u.quad = [origin_x, origin_y, quad_w, quad_h];
        rig.u.screen = [config.width as f32, screen_h, alpha, 0.0];

        powers.step(dt as f32, &style, &follower, &rig, q, screen_h, alpha);
        yarn.step(dt as f32, sample.1, config.width as f32, screen_h);

        fx.clear();
        if alpha > 0.01 {
            powers.draw(&mut fx, &style, alpha);
            draw_cat_effects(&mut fx, &follower, &rig, &style, look, q, screen_h, alpha);
        }
        yarn.draw(&mut fx, look);

        let frame = match wgpu_surface.get_current_texture() {
            Ok(f) => f,
            Err(wgpu::SurfaceError::Lost | wgpu::SurfaceError::Outdated) => {
                wgpu_surface.configure(&device, &config);
                continue;
            }
            Err(wgpu::SurfaceError::Timeout) => continue,
            Err(e) => {
                log::warn!("Surface error: {:?}", e);
                continue;
            }
        };
        let view = frame.texture.create_view(&Default::default());
        renderer.render_frame(
            &device,
            &queue,
            &view,
            config.width,
            config.height,
            &rig.u,
            &rig.prims,
            &fx.verts,
        );
        frame.present();
        if !sync_armed {
            surface.set_input_region(None);
            surface.commit();
            let _ = conn.flush();
            sync_started = Instant::now();
            sync_armed = true;
        }

        // Keep frame pacing gentle (~60fps)
        let frame_dur = now.elapsed();
        if frame_dur < Duration::from_millis(16) {
            std::thread::sleep(Duration::from_millis(16) - frame_dur);
        }
    }

    Ok(())
}
