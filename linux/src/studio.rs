use eframe::egui;
use crate::lang;
use crate::model::{Look, Model};
use crate::style::{Accessory, Animal, Pattern, Power, Style};
use crate::toys::Plaything;

#[derive(PartialEq, Eq)]
enum Tab {
    Styles,
    Cursor,
    Language,
}

struct StudioApp {
    model: Model,
    tab: Tab,
    dirty: bool,
}

impl StudioApp {
    fn new() -> Self {
        Self {
            model: Model::load(),
            tab: Tab::Styles,
            dirty: false,
        }
    }

    fn save_if_dirty(&mut self) {
        if self.dirty {
            self.model.save();
            self.dirty = false;
        }
    }
}

impl eframe::App for StudioApp {
    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        egui::TopBottomPanel::top("tabs").show(ctx, |ui| {
            ui.horizontal(|ui| {
                ui.heading("Cat Cursor Studio");
                ui.separator();
                ui.selectable_value(&mut self.tab, Tab::Styles, "Styles");
                ui.selectable_value(&mut self.tab, Tab::Cursor, "Cursor");
                ui.selectable_value(&mut self.tab, Tab::Language, "Language");
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    if ui.button(if self.model.config.look == Look::Yarn { "Theme: Yarn" } else { "Theme: Gold" }).clicked() {
                        self.model.config.look = match self.model.config.look {
                            Look::Yarn => Look::Parts,
                            Look::Parts => Look::Yarn,
                        };
                        self.dirty = true;
                    }
                });
            });
        });

        egui::CentralPanel::default().show(ctx, |ui| {
            egui::ScrollArea::vertical().show(ui, |ui| match self.tab {
                Tab::Styles => self.ui_styles(ui),
                Tab::Cursor => self.ui_cursor(ui),
                Tab::Language => self.ui_language(ui),
            });
        });

        self.save_if_dirty();
    }
}

impl StudioApp {
    fn ui_styles(&mut self, ui: &mut egui::Ui) {
        ui.label(egui::RichText::new("Characters & Superheroes").strong());
        let all = self.model.all_styles();
        ui.horizontal_wrapped(|ui| {
            for s in &all {
                let selected = self.model.config.selected == s.id;
                let label = if s.hero.is_some() {
                    format!("★ {}", s.title())
                } else {
                    s.title()
                };
                if ui.selectable_label(selected, label).clicked() {
                    self.model.config.selected = s.id.clone();
                    self.dirty = true;
                }
            }
        });

        ui.separator();
        ui.horizontal(|ui| {
            if ui.button("Surprise me").clicked() {
                let r = Style::random();
                self.model.config.selected = r.id.clone();
                self.model.custom.push(r);
                self.dirty = true;
            }
            let is_custom = self
                .model
                .custom
                .iter()
                .any(|s| s.id == self.model.config.selected);
            if is_custom && ui.button("Delete custom").clicked() {
                self.model.remove_current();
                self.dirty = true;
            }
        });

        ui.separator();
        let mut cur = self.model.current();
        let mut edited = false;

        egui::Grid::new("style-editor").num_columns(2).spacing([12.0, 8.0]).show(ui, |ui| {
            ui.label("Name:");
            edited |= ui.text_edit_singleline(&mut cur.name).changed();
            ui.end_row();

            ui.label("Animal:");
            egui::ComboBox::from_id_salt("animal")
                .selected_text(cur.animal.raw())
                .show_ui(ui, |ui| {
                    for a in Animal::ALL {
                        edited |= ui.selectable_value(&mut cur.animal, a, a.raw()).changed();
                    }
                });
            ui.end_row();

            ui.label("Pattern:");
            egui::ComboBox::from_id_salt("pattern")
                .selected_text(format!("{:?}", cur.pattern))
                .show_ui(ui, |ui| {
                    for p in Pattern::ALL {
                        edited |= ui.selectable_value(&mut cur.pattern, p, format!("{:?}", p)).changed();
                    }
                });
            ui.end_row();

            ui.label("Accessory:");
            egui::ComboBox::from_id_salt("acc")
                .selected_text(cur.accessory.raw())
                .show_ui(ui, |ui| {
                    for a in Accessory::ALL {
                        edited |= ui.selectable_value(&mut cur.accessory, a, a.raw()).changed();
                    }
                });
            ui.end_row();

            ui.label("Power:");
            let mut pow = cur.hero.unwrap_or(Power::None);
            egui::ComboBox::from_id_salt("pow")
                .selected_text(pow.raw())
                .show_ui(ui, |ui| {
                    for p in Power::ALL {
                        if ui.selectable_value(&mut pow, p, p.raw()).changed() {
                            cur.hero = if p == Power::None { None } else { Some(p) };
                            edited = true;
                        }
                    }
                });
            ui.end_row();

            ui.label("Fur hex:");
            edited |= ui.text_edit_singleline(&mut cur.fur).changed();
            ui.end_row();

            ui.label("Fur 2 hex:");
            edited |= ui.text_edit_singleline(&mut cur.fur2).changed();
            ui.end_row();

            ui.label("Eye hex:");
            edited |= ui.text_edit_singleline(&mut cur.eye).changed();
            ui.end_row();

            ui.label("Accent hex:");
            edited |= ui.text_edit_singleline(&mut cur.accent).changed();
            ui.end_row();

            ui.label("Chub:");
            edited |= ui.add(egui::Slider::new(&mut cur.chub, 0.7..=1.5)).changed();
            ui.end_row();

            ui.label("Head size:");
            edited |= ui.add(egui::Slider::new(&mut cur.head, 0.7..=1.4)).changed();
            ui.end_row();

            ui.label("Ears:");
            edited |= ui.add(egui::Slider::new(&mut cur.ears, 0.6..=1.5)).changed();
            ui.end_row();

            ui.label("Tail:");
            edited |= ui.add(egui::Slider::new(&mut cur.tail, 0.5..=1.5)).changed();
            ui.end_row();

            ui.label("Fluff:");
            edited |= ui.add(egui::Slider::new(&mut cur.fluff, 0.7..=3.0)).changed();
            ui.end_row();
        });

        if edited {
            let new_vals = cur;
            self.model.edit_current(|s| {
                let id = s.id.clone();
                *s = new_vals;
                s.id = id;
            });
            self.dirty = true;
        }
    }

    fn ui_cursor(&mut self, ui: &mut egui::Ui) {
        let c = &mut self.model.config;
        let mut ch = false;
        ch |= ui.checkbox(&mut c.enabled, "Enabled (Ctrl+Alt+Shift+C)").changed();
        ch |= ui.checkbox(&mut c.companion, "Companion mode (keep system cursor visible)").changed();
        ch |= ui.checkbox(&mut c.naps, "Allow naps when idle").changed();
        ch |= ui.checkbox(&mut c.hide_typing, "Fade out while typing").changed();
        ch |= ui.add(egui::Slider::new(&mut c.size, 36.0..=150.0).text("Size (%)")).changed();
        ch |= ui.add(egui::Slider::new(&mut c.opacity, 0.25..=1.0).text("Opacity")).changed();
        ch |= ui.add(egui::Slider::new(&mut c.sensitivity, 0.3..=2.5).text("Input sensitivity")).changed();
        ui.separator();
        ch |= ui.checkbox(&mut c.sounds, "Sound effects").changed();
        ch |= ui.add(egui::Slider::new(&mut c.sound_volume, 0.0..=1.0).text("Volume")).changed();
        ui.separator();
        ui.label("Idle Toy:");
        ui.horizontal_wrapped(|ui| {
            for t in Plaything::ALL {
                ch |= ui.selectable_value(&mut c.toy, t, t.label()).changed();
            }
        });
        if ch {
            self.dirty = true;
        }
    }

    fn ui_language(&mut self, ui: &mut egui::Ui) {
        let langs = lang::available();
        let cur = &mut self.model.config.language;
        let mut ch = false;
        if ui.selectable_label(cur.is_empty(), "System default").clicked() {
            cur.clear();
            lang::use_lang("");
            ch = true;
        }
        for (id, name) in langs {
            if ui.selectable_label(*cur == id, format!("{} ({})", name, id)).clicked() {
                *cur = id.clone();
                lang::use_lang(&id);
                ch = true;
            }
        }
        if ch {
            self.dirty = true;
        }
    }
}

pub fn run_studio() -> Result<(), String> {
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([620.0, 560.0])
            .with_title("Cat Cursor Studio"),
        ..Default::default()
    };
    eframe::run_native(
        "Cat Cursor Studio",
        options,
        Box::new(|_cc| Ok(Box::new(StudioApp::new()))),
    )
    .map_err(|e| format!("Studio failed: {}", e))
}
