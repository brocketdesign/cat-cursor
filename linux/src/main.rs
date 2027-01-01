mod effects;
mod follower;
mod lang;
mod math;
mod model;
mod platform;
mod pose;
mod renderer;
mod rig;
mod sounds;
mod studio;
mod style;
mod toys;
mod tray;

use std::f32::consts::PI;
use std::sync::atomic::AtomicBool;
use std::sync::mpsc;
use std::sync::{Arc, Mutex};

use follower::{Follower, MouseSample};
use math::{wrap_angle, V2};
use model::Model;
use platform::Backend;
use pose::Act;
use style::Style;
use toys::Plaything;

fn run_logic_test() -> bool {
    let mut ok = true;
    let mut check = |name: &str, cond: bool, note: &str| {
        println!("{} {} {}", if cond { "PASS" } else { "FAIL" }, name, note);
        ok = ok && cond;
    };

    let run = |secs: f64, f: &mut Follower, g: &dyn Fn(f64, usize) -> MouseSample| -> Vec<Act> {
        let mut acts = Vec::new();
        let steps = (secs * 60.0) as usize;
        for i in 0..steps {
            f.step(1.0 / 60.0, g(i as f64 / 60.0, i));
            acts.push(f.anim.act);
        }
        acts
    };
    let at = |x: f32, y: f32| MouseSample {
        p: V2::new(x, y),
        ..Default::default()
    };
    let fresh = || {
        let mut f = Follower::default();
        f.size = 0.72;
        f.jump(V2::new(500.0, 500.0));
        run(1.5, &mut f, &|_, _| at(500.0, 500.0));
        f
    };

    let f = fresh();
    check("settles to idle", f.anim.act == Act::Idle, f.anim.act.raw());

    let mut f = fresh();
    let acts = run(0.6, &mut f, &|_, _| at(900.0, 500.0));
    check("runs right", acts.contains(&Act::Run), "");
    check("catches up right", (f.pos - V2::new(900.0, 500.0)).len() < 45.0, "");

    let mut f = fresh();
    let acts = run(1.0, &mut f, &|t, _| at(500.0 + 90.0 * t as f32, 500.0));
    check("slow move walks", acts.contains(&Act::Walk), "");

    let mut f = fresh();
    let acts = run(0.1, &mut f, &|_, i| MouseSample {
        p: V2::new(500.0, 500.0),
        left_clicks: if i == 2 { 1 } else { 0 },
        ..Default::default()
    });
    check("left click", acts.contains(&Act::LeftPaw), "");

    let mut f = fresh();
    let acts = run(0.1, &mut f, &|_, i| MouseSample {
        p: V2::new(500.0, 500.0),
        right_clicks: if i == 2 { 1 } else { 0 },
        ..Default::default()
    });
    check("right click", acts.contains(&Act::RightPaw), "");

    let mut f = fresh();
    let acts = run(0.1, &mut f, &|_, i| MouseSample {
        p: V2::new(500.0, 500.0),
        other_clicks: if i == 2 { 1 } else { 0 },
        ..Default::default()
    });
    check("middle click", acts.contains(&Act::BothPaws), "");

    let mut f = fresh();
    let acts = run(0.4, &mut f, &|_, _| MouseSample {
        p: V2::new(500.0, 500.0),
        scroll: 4.0,
        ..Default::default()
    });
    check("scroll rolls", acts.contains(&Act::Roll), "");

    let mut f = fresh();
    let acts = run(1.6, &mut f, &|t, _| {
        at(500.0 + 35.0 * (t as f32 * 2.0 * PI * 3.0).sin(), 500.0)
    });
    check("gentle shake purrs", acts.contains(&Act::Purr) && !acts.contains(&Act::Fall), "");

    let mut f = fresh();
    let acts = run(1.6, &mut f, &|t, _| {
        at(500.0 + 150.0 * (t as f32 * 2.0 * PI * 4.0).sin(), 500.0)
    });
    check("hard shake falls", acts.contains(&Act::Fall) && !acts.contains(&Act::Purr), "");

    let mut f = fresh();
    let acts = run(60.0, &mut f, &|_, _| at(500.0, 500.0));
    check("sits then sleeps", acts.contains(&Act::Sit) && f.anim.act == Act::Sleep, "");

    let mut f = fresh();
    f.toy = Plaything::Yarn;
    let acts = run(40.0, &mut f, &|_, _| at(500.0, 500.0));
    check("plays with yarn when idle", acts.contains(&Act::Play), "");

    let mut f = fresh();
    run(0.6, &mut f, &|_, _| at(900.0, 500.0));
    run(1.5, &mut f, &|_, _| at(900.0, 500.0));
    check(
        "turns back to face viewer",
        wrap_angle(f.anim.heading + 0.8).abs() < 0.15,
        &format!("{}", f.anim.heading),
    );

    let builtins = Style::builtins();
    check("has 12 built-ins + 6 heroes", builtins.len() == 18, &format!("{}", builtins.len()));
    let langs = lang::available();
    check("loads embedded languages", langs.len() >= 5, &format!("{}", langs.len()));

    for _ in 0..50 {
        let r = Style::random();
        let json = serde_json::to_string(&r).unwrap();
        let back: Style = serde_json::from_str(&json).unwrap();
        if back != r {
            check("style serde roundtrip", false, "");
            break;
        }
    }
    check("style serde roundtrip", true, "");

    ok
}

fn main() {
    env_logger::Builder::from_env(env_logger::Env::default().default_filter_or("warn")).init();
    let args: Vec<String> = std::env::args().collect();

    if args.iter().any(|a| a == "--logictest") {
        std::process::exit(if run_logic_test() { 0 } else { 1 });
    }

    if let Some(i) = args.iter().position(|a| a == "--render-test") {
        let out = args.get(i + 1).map(|s| s.as_str()).unwrap_or("/tmp/cat_test.png");
        let style_id = args.get(i + 2).map(|s| s.as_str()).unwrap_or("marmalade");
        let style = Style::builtins()
            .into_iter()
            .find(|s| s.id == style_id)
            .unwrap_or_else(|| Style::builtins()[0].clone());
        match renderer::render_test_png(out, &style) {
            Ok(()) => {
                println!("Rendered {} to {}", style.name, out);
                return;
            }
            Err(e) => {
                eprintln!("Render test failed: {}", e);
                std::process::exit(1);
            }
        }
    }

    if args.iter().any(|a| a == "--settings") {
        if let Err(e) = studio::run_studio() {
            eprintln!("{}", e);
            std::process::exit(1);
        }
        return;
    }

    let mut backend = Backend::Auto;
    if let Some(i) = args.iter().position(|a| a == "--backend") {
        if let Some(b) = args.get(i + 1) {
            backend = match b.as_str() {
                "wayland" => Backend::Wayland,
                "x11" => Backend::X11,
                _ => Backend::Auto,
            };
        }
    }

    let duration_secs = args
        .iter()
        .position(|a| a == "--duration")
        .and_then(|i| args.get(i + 1))
        .and_then(|s| s.parse::<f64>().ok());

    let model = Arc::new(Mutex::new(Model::load()));
    if args.iter().any(|a| a == "--companion") {
        model.lock().unwrap().config.companion = true;
    }
    if let Some(i) = args.iter().position(|a| a == "--style") {
        if let Some(id) = args.get(i + 1) {
            model.lock().unwrap().config.selected = id.clone();
        }
    }

    let running = Arc::new(AtomicBool::new(true));
    let _ = signal_hook::flag::register(signal_hook::consts::SIGINT, Arc::clone(&running));
    let _ = signal_hook::flag::register(signal_hook::consts::SIGTERM, Arc::clone(&running));

    let (tx, rx) = mpsc::channel();
    tray::spawn_tray(Arc::clone(&model), tx);

    let res = match backend.resolve() {
        Backend::Wayland | Backend::Auto => platform::wayland::run_wayland(model, rx, running, duration_secs),
        Backend::X11 => platform::x11::run_x11(model, rx, running, duration_secs),
    };

    if let Err(e) = res {
        log::error!("{}", e);
        std::process::exit(1);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn logic_suite() {
        assert!(run_logic_test());
    }
}
