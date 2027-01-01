use std::process::Command;
use std::sync::mpsc::Sender;
use std::sync::{Arc, Mutex};

use ksni::{menu::*, Tray, TrayService};

use crate::model::Model;
use crate::platform::wayland::AppEvent;
use crate::style::Style;
use crate::toys::Plaything;

struct CatTray {
    model: Arc<Mutex<Model>>,
    tx: Sender<AppEvent>,
}

impl Tray for CatTray {
    fn id(&self) -> String {
        "cat-cursor".into()
    }

    fn title(&self) -> String {
        "Cat Cursor".into()
    }

    fn icon_name(&self) -> String {
        "input-mouse".into()
    }

    fn menu(&self) -> Vec<MenuItem<Self>> {
        let (enabled, selected, sounds, toy) = {
            let m = self.model.lock().unwrap();
            (
                m.config.enabled,
                m.config.selected.clone(),
                m.config.sounds,
                m.config.toy,
            )
        };

        let builtins = Style::builtins();
        let style_items: Vec<MenuItem<Self>> = builtins
            .iter()
            .map(|s| {
                let id = s.id.clone();
                let label = if s.hero.is_some() {
                    format!("★ {}", s.title())
                } else {
                    s.title()
                };
                MenuItem::Checkmark(CheckmarkItem {
                    label,
                    checked: selected == id,
                    activate: Box::new(move |this: &mut Self| {
                        let mut m = this.model.lock().unwrap();
                        m.config.selected = id.clone();
                        m.save_config();
                    }),
                    ..Default::default()
                })
            })
            .collect();

        let toy_items: Vec<MenuItem<Self>> = Plaything::ALL
            .iter()
            .map(|t| {
                let tv = *t;
                MenuItem::Checkmark(CheckmarkItem {
                    label: tv.label(),
                    checked: toy == tv,
                    activate: Box::new(move |this: &mut Self| {
                        let mut m = this.model.lock().unwrap();
                        m.config.toy = tv;
                        m.save_config();
                    }),
                    ..Default::default()
                })
            })
            .collect();

        vec![
            MenuItem::Checkmark(CheckmarkItem {
                label: "Enabled (Ctrl+Alt+Shift+C)".into(),
                checked: enabled,
                activate: Box::new(|this: &mut Self| {
                    let _ = this.tx.send(AppEvent::Toggle);
                }),
                ..Default::default()
            }),
            MenuItem::Standard(StandardItem {
                label: "Sync Cursor Position (Ctrl+Alt+Shift+S)".into(),
                activate: Box::new(|this: &mut Self| {
                    let _ = this.tx.send(AppEvent::SyncCursor);
                }),
                ..Default::default()
            }),
            MenuItem::Standard(StandardItem {
                label: "Toss / Remove Yarn Ball".into(),
                activate: Box::new(|this: &mut Self| {
                    let _ = this.tx.send(AppEvent::TossYarn);
                }),
                ..Default::default()
            }),
            MenuItem::Separator,
            MenuItem::SubMenu(SubMenu {
                label: "Character".into(),
                submenu: style_items,
                ..Default::default()
            }),
            MenuItem::SubMenu(SubMenu {
                label: "Toy".into(),
                submenu: toy_items,
                ..Default::default()
            }),
            MenuItem::Checkmark(CheckmarkItem {
                label: "Sounds".into(),
                checked: sounds,
                activate: Box::new(|this: &mut Self| {
                    let mut m = this.model.lock().unwrap();
                    m.config.sounds = !m.config.sounds;
                    m.save_config();
                }),
                ..Default::default()
            }),
            MenuItem::Separator,
            MenuItem::Standard(StandardItem {
                label: "Settings Studio…".into(),
                activate: Box::new(|_this: &mut Self| {
                    if let Ok(exe) = std::env::current_exe() {
                        let _ = Command::new(exe).arg("--settings").spawn();
                    }
                }),
                ..Default::default()
            }),
            MenuItem::Standard(StandardItem {
                label: "Quit".into(),
                activate: Box::new(|this: &mut Self| {
                    let _ = this.tx.send(AppEvent::Quit);
                }),
                ..Default::default()
            }),
        ]
    }
}

pub fn spawn_tray(model: Arc<Mutex<Model>>, tx: Sender<AppEvent>) {
    let service = TrayService::new(CatTray { model, tx });
    let _handle = service.spawn();
}
