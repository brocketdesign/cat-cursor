use std::collections::HashMap;
use std::io::Cursor;
use std::path::{Path, PathBuf};
use std::sync::mpsc::{self, Sender};
use std::thread;
use std::time::{Duration, Instant};

use crate::pose::Act;
use crate::style::Animal;

enum SoundCmd {
    Play { name: String, volume: f32 },
}

pub struct SoundEngine {
    tx: Option<Sender<SoundCmd>>,
}

impl SoundEngine {
    pub fn new() -> Self {
        let dir = find_sounds_dir();
        if dir.is_none() {
            log::warn!("Sounds directory not found; audio disabled");
            return Self { tx: None };
        }
        let dir = dir.unwrap();
        let (tx, rx) = mpsc::channel::<SoundCmd>();

        thread::Builder::new()
            .name("cat-sounds".into())
            .spawn(move || {
                let Ok((_stream, handle)) = rodio::OutputStream::try_default() else {
                    log::warn!("Audio output unavailable; running muted");
                    return;
                };
                let mut cache: HashMap<String, Vec<u8>> = HashMap::new();
                let mut last_played: HashMap<String, Instant> = HashMap::new();

                let names = [
                    "tap",
                    "tap2",
                    "roll",
                    "purr",
                    "fall",
                    "voice-cat",
                    "voice-fox",
                    "voice-bunny",
                    "voice-bear",
                    "voice-dog",
                    "voice-picture",
                ];
                for n in names {
                    let p = dir.join(format!("{}.wav", n));
                    if let Ok(bytes) = std::fs::read(&p) {
                        cache.insert(n.to_string(), bytes);
                    }
                }

                while let Ok(cmd) = rx.recv() {
                    match cmd {
                        SoundCmd::Play { name, volume } => {
                            let is_tap = name == "tap" || name == "tap2";
                            if !is_tap {
                                if let Some(prev) = last_played.get(&name) {
                                    if prev.elapsed() < Duration::from_millis(450) {
                                        continue;
                                    }
                                }
                            }
                            if let Some(bytes) = cache.get(&name) {
                                if let Ok(src) = rodio::Decoder::new(Cursor::new(bytes.clone())) {
                                    if let Ok(sink) = rodio::Sink::try_new(&handle) {
                                        sink.set_volume(volume.clamp(0.0, 1.0));
                                        sink.append(src);
                                        sink.detach();
                                        last_played.insert(name, Instant::now());
                                    }
                                }
                            }
                        }
                    }
                }
            })
            .ok();

        Self { tx: Some(tx) }
    }

    pub fn play_cue(&self, act: Act, animal: Animal, volume: f32) {
        let Some(tx) = &self.tx else { return };
        let name = match act {
            Act::LeftPaw | Act::BothPaws => "tap".to_string(),
            Act::RightPaw => "tap2".to_string(),
            Act::Roll => "roll".to_string(),
            Act::Purr => "purr".to_string(),
            Act::Fall => "fall".to_string(),
            Act::Meow => format!("voice-{}", animal.raw()),
            _ => return,
        };
        let _ = tx.send(SoundCmd::Play { name, volume });
    }
}

fn find_sounds_dir() -> Option<PathBuf> {
    let mut candidates = vec![
        PathBuf::from("Sounds"),
        PathBuf::from("../Sounds"),
        PathBuf::from("/usr/share/cat-cursor/Sounds"),
    ];
    if let Ok(exe) = std::env::current_exe() {
        if let Some(parent) = exe.parent() {
            candidates.push(parent.join("Sounds"));
            candidates.push(parent.join("../Sounds"));
            candidates.push(parent.join("../../Sounds"));
        }
    }
    candidates.into_iter().find(|p| Path::new(p).is_dir())
}
