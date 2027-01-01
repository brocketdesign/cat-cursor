use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::sync::{OnceLock, RwLock};
use serde::Deserialize;

#[derive(Clone, Debug)]
pub struct Language {
    pub id: String,
    pub name: String,
    pub code: String,
    pub texts: HashMap<String, String>,
}

#[derive(Deserialize)]
struct LangFile {
    language: String,
    #[serde(default)]
    code: String,
    texts: HashMap<String, serde_json::Value>,
}

struct LangState {
    all: Vec<Language>,
    current_idx: usize,
}

static STATE: OnceLock<RwLock<LangState>> = OnceLock::new();

fn embedded_files() -> Vec<(&'static str, &'static str)> {
    vec![
        ("en", include_str!("../../Languages/en.json")),
        ("es", include_str!("../../Languages/es.json")),
        ("fr", include_str!("../../Languages/fr.json")),
        ("ja", include_str!("../../Languages/ja.json")),
        ("zh-Hans", include_str!("../../Languages/zh-Hans.json")),
    ]
}

fn parse_lang(id: &str, raw: &str) -> Option<Language> {
    let f: LangFile = serde_json::from_str(raw).ok()?;
    let name = f.language.trim().to_string();
    if name.is_empty() {
        return None;
    }
    let mut texts = HashMap::new();
    for (k, v) in f.texts {
        if let Some(s) = v.as_str() {
            let trimmed = s.trim();
            if !trimmed.is_empty() && trimmed.len() <= 600 {
                texts.insert(k, s.to_string());
            }
        }
    }
    if texts.is_empty() {
        return None;
    }
    Some(Language {
        id: id.to_string(),
        name,
        code: if f.code.is_empty() { id.to_string() } else { f.code },
        texts,
    })
}

fn init_state() -> RwLock<LangState> {
    let mut all = Vec::new();
    for (id, src) in embedded_files() {
        if let Some(lang) = parse_lang(id, src) {
            all.push(lang);
        }
    }
    // Also scan runtime Languages/ folder if present
    let mut dirs_to_check: Vec<PathBuf> = vec![PathBuf::from("Languages"), PathBuf::from("../Languages")];
    if let Ok(d) = std::env::var("CATCURSOR_DIR") {
        dirs_to_check.push(Path::new(&d).join("Languages"));
    } else if let Some(cfg) = dirs::config_dir() {
        dirs_to_check.push(cfg.join("cat-cursor").join("Languages"));
    }
    for dir in dirs_to_check {
        if let Ok(entries) = std::fs::read_dir(dir) {
            for e in entries.flatten() {
                let p = e.path();
                if p.extension().and_then(|s| s.to_str()) == Some("json") {
                    if let Some(stem) = p.file_stem().and_then(|s| s.to_str()) {
                        if all.iter().any(|l| l.id == stem) {
                            continue;
                        }
                        if let Ok(raw) = std::fs::read_to_string(&p) {
                            if let Some(lang) = parse_lang(stem, &raw) {
                                all.push(lang);
                            }
                        }
                    }
                }
            }
        }
    }
    let current_idx = match_system(&all).unwrap_or(0);
    RwLock::new(LangState { all, current_idx })
}

fn normalize_code(c: &str) -> String {
    c.replace('_', "-").to_ascii_lowercase()
}

fn match_system(all: &[Language]) -> Option<usize> {
    let env_lang = std::env::var("LC_ALL")
        .or_else(|_| std::env::var("LC_MESSAGES"))
        .or_else(|_| std::env::var("LANG"))
        .unwrap_or_default();
    let code = env_lang.split('.').next().unwrap_or("");
    if code.is_empty() {
        return None;
    }
    let norm = normalize_code(code);
    // Avoid giving Simplified Chinese to Traditional readers
    if norm.starts_with("zh-hant") || norm.contains("-tw") || norm.contains("-hk") || norm.contains("-mo") {
        return all.iter().position(|l| l.id == "en");
    }
    if norm.starts_with("zh") {
        return all.iter().position(|l| l.id == "zh-Hans");
    }
    if let Some(i) = all.iter().position(|l| normalize_code(&l.code) == norm || normalize_code(&l.id) == norm) {
        return Some(i);
    }
    let base = norm.split('-').next().unwrap_or("");
    all.iter().position(|l| {
        let lc = normalize_code(&l.code);
        lc == base || lc.split('-').next().unwrap_or("") == base
    })
}

pub fn use_lang(id: &str) {
    let st = STATE.get_or_init(init_state);
    let mut g = st.write().unwrap();
    if id.is_empty() {
        g.current_idx = match_system(&g.all).unwrap_or(0);
    } else if let Some(i) = g.all.iter().position(|l| l.id == id) {
        g.current_idx = i;
    }
}

#[allow(dead_code)]
pub fn current_id() -> String {
    let st = STATE.get_or_init(init_state);
    let g = st.read().unwrap();
    g.all.get(g.current_idx).map(|l| l.id.clone()).unwrap_or_else(|| "en".into())
}

pub fn available() -> Vec<(String, String)> {
    let st = STATE.get_or_init(init_state);
    let g = st.read().unwrap();
    g.all.iter().map(|l| (l.id.clone(), l.name.clone())).collect()
}

pub fn tr(key: &str) -> String {
    let st = STATE.get_or_init(init_state);
    let g = st.read().unwrap();
    let cur = g.all.get(g.current_idx);
    let en = g.all.iter().find(|l| l.id == "en");
    if let Some(l) = cur {
        if let Some(v) = l.texts.get(key) {
            return v.clone();
        }
    }
    if let Some(l) = en {
        if let Some(v) = l.texts.get(key) {
            return v.clone();
        }
    }
    key.to_string()
}

#[allow(dead_code)]
pub fn tr_fill(key: &str, vars: &[(&str, &str)]) -> String {
    let mut s = tr(key);
    for (k, v) in vars {
        s = s.replace(&format!("{{{}}}", k), v);
    }
    s
}
