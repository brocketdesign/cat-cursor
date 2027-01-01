use serde::{Deserialize, Serialize};
use std::path::PathBuf;
use std::time::SystemTime;
use crate::style::Style;
use crate::toys::Plaything;

#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Look {
    Yarn,
    Parts,
}

impl Look {
    pub fn accent_hex(self) -> &'static str {
        match self {
            Look::Yarn => "C23A54",
            Look::Parts => "E5B437",
        }
    }
    pub fn dark_hex(self) -> &'static str {
        match self {
            Look::Yarn => "8E2239",
            Look::Parts => "B98A1E",
        }
    }
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(default)]
pub struct Config {
    pub selected: String,
    pub enabled: bool,
    pub size: f32,
    pub opacity: f32,
    pub hide_pointer: bool,
    pub show_dot: bool,
    pub hide_typing: bool,
    pub naps: bool,
    pub sounds: bool,
    pub sound_volume: f32,
    pub language: String,
    pub look: Look,
    pub toy: Plaything,
    pub sensitivity: f32,
    pub companion: bool,
}

impl Default for Config {
    fn default() -> Self {
        Self {
            selected: "midnight".into(),
            enabled: true,
            size: 72.0,
            opacity: 1.0,
            hide_pointer: true,
            show_dot: true,
            hide_typing: true,
            naps: true,
            sounds: true,
            sound_volume: 0.5,
            language: String::new(),
            look: Look::Yarn,
            toy: Plaything::Yarn,
            sensitivity: 1.0,
            companion: true,
        }
    }
}

pub fn store_dir() -> PathBuf {
    if let Ok(d) = std::env::var("CATCURSOR_DIR") {
        PathBuf::from(d)
    } else if let Some(cfg) = dirs::config_dir() {
        cfg.join("cat-cursor")
    } else {
        PathBuf::from(".cat-cursor")
    }
}

pub fn config_path() -> PathBuf {
    store_dir().join("config.json")
}

pub fn styles_path() -> PathBuf {
    store_dir().join("styles.json")
}

pub struct Model {
    pub config: Config,
    pub custom: Vec<Style>,
    last_config_mtime: Option<SystemTime>,
    last_styles_mtime: Option<SystemTime>,
}

impl Model {
    pub fn load() -> Self {
        let dir = store_dir();
        let _ = std::fs::create_dir_all(&dir);
        let cfg_p = config_path();
        let sty_p = styles_path();

        let config = std::fs::read_to_string(&cfg_p)
            .ok()
            .and_then(|s| serde_json::from_str::<Config>(&s).ok())
            .unwrap_or_default();

        let custom = std::fs::read_to_string(&sty_p)
            .ok()
            .and_then(|s| serde_json::from_str::<Vec<Style>>(&s).ok())
            .unwrap_or_default();

        let last_config_mtime = std::fs::metadata(&cfg_p).and_then(|m| m.modified()).ok();
        let last_styles_mtime = std::fs::metadata(&sty_p).and_then(|m| m.modified()).ok();

        crate::lang::use_lang(&config.language);
        Self {
            config,
            custom,
            last_config_mtime,
            last_styles_mtime,
        }
    }

    pub fn save_config(&mut self) {
        let dir = store_dir();
        let _ = std::fs::create_dir_all(&dir);
        let p = config_path();
        if let Ok(json) = serde_json::to_string_pretty(&self.config) {
            let _ = std::fs::write(&p, json);
            self.last_config_mtime = std::fs::metadata(&p).and_then(|m| m.modified()).ok();
        }
    }

    pub fn save_styles(&mut self) {
        let dir = store_dir();
        let _ = std::fs::create_dir_all(&dir);
        let p = styles_path();
        if let Ok(json) = serde_json::to_string_pretty(&self.custom) {
            let _ = std::fs::write(&p, json);
            self.last_styles_mtime = std::fs::metadata(&p).and_then(|m| m.modified()).ok();
        }
    }

    pub fn save(&mut self) {
        self.save_config();
        self.save_styles();
    }

    /// Hot-reload config/styles if modified externally (e.g. by the `--settings` Studio process).
    pub fn reload_if_changed(&mut self) -> bool {
        let mut changed = false;
        let cfg_p = config_path();
        if let Ok(mt) = std::fs::metadata(&cfg_p).and_then(|m| m.modified()) {
            if self.last_config_mtime != Some(mt) {
                if let Ok(s) = std::fs::read_to_string(&cfg_p) {
                    if let Ok(c) = serde_json::from_str::<Config>(&s) {
                        self.config = c;
                        self.last_config_mtime = Some(mt);
                        crate::lang::use_lang(&self.config.language);
                        changed = true;
                    }
                }
            }
        }
        let sty_p = styles_path();
        if let Ok(mt) = std::fs::metadata(&sty_p).and_then(|m| m.modified()) {
            if self.last_styles_mtime != Some(mt) {
                if let Ok(s) = std::fs::read_to_string(&sty_p) {
                    if let Ok(st) = serde_json::from_str::<Vec<Style>>(&s) {
                        self.custom = st;
                        self.last_styles_mtime = Some(mt);
                        changed = true;
                    }
                }
            }
        }
        changed
    }

    pub fn all_styles(&self) -> Vec<Style> {
        let mut v = Style::builtins();
        v.extend(self.custom.iter().cloned());
        v
    }

    pub fn current(&self) -> Style {
        if let Some(s) = self.custom.iter().find(|s| s.id == self.config.selected) {
            return s.clone();
        }
        if let Some(s) = Style::builtins().into_iter().find(|s| s.id == self.config.selected) {
            return s;
        }
        Style::builtins()[0].clone()
    }

    pub fn edit_current<F: FnOnce(&mut Style)>(&mut self, f: F) {
        let id = self.config.selected.clone();
        if let Some(pos) = self.custom.iter().position(|s| s.id == id) {
            f(&mut self.custom[pos]);
        } else {
            let mut copy = self.current();
            copy.id = format!("custom-{}", rand::random::<u32>());
            copy.name = format!("{} copy", copy.name);
            f(&mut copy);
            self.config.selected = copy.id.clone();
            self.custom.push(copy);
        }
    }

    pub fn remove_current(&mut self) {
        let id = self.config.selected.clone();
        if let Some(pos) = self.custom.iter().position(|s| s.id == id) {
            self.custom.remove(pos);
            self.config.selected = "midnight".into();
        }
    }
}
