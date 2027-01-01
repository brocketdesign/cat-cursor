use rand::Rng;
use serde::{Deserialize, Serialize};
use crate::lang::tr;

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Animal {
    Cat,
    Fox,
    Bunny,
    Bear,
    Dog,
    Picture,
}

impl Animal {
    pub const ALL: [Animal; 6] = [
        Animal::Cat,
        Animal::Fox,
        Animal::Bunny,
        Animal::Bear,
        Animal::Dog,
        Animal::Picture,
    ];

    pub fn raw(self) -> &'static str {
        match self {
            Animal::Cat => "cat",
            Animal::Fox => "fox",
            Animal::Bunny => "bunny",
            Animal::Bear => "bear",
            Animal::Dog => "dog",
            Animal::Picture => "picture",
        }
    }

    pub fn index(self) -> usize {
        match self {
            Animal::Cat => 0,
            Animal::Fox => 1,
            Animal::Bunny => 2,
            Animal::Bear => 3,
            Animal::Dog => 4,
            Animal::Picture => 5,
        }
    }

    pub fn default_word(self) -> &'static str {
        match self {
            Animal::Cat => "MEOW!",
            Animal::Fox => "YIP!",
            Animal::Bunny => "SQUEAK!",
            Animal::Bear => "ROAR!",
            Animal::Dog => "WOOF!",
            Animal::Picture => "HEY!",
        }
    }

    #[allow(dead_code)]
    pub fn label(self) -> String {
        tr(&format!("animal.{}", self.raw()))
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, Serialize, Deserialize)]
#[repr(i32)]
pub enum Pattern {
    Solid = 0,
    Tabby = 1,
    Tuxedo = 2,
    Patches = 3,
    Points = 4,
    Spots = 5,
    Suit = 6,
    Hood = 7,
}

impl Pattern {
    pub const ALL: [Pattern; 8] = [
        Pattern::Solid,
        Pattern::Tabby,
        Pattern::Tuxedo,
        Pattern::Patches,
        Pattern::Points,
        Pattern::Spots,
        Pattern::Suit,
        Pattern::Hood,
    ];
    pub fn raw(self) -> i32 {
        self as i32
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Accessory {
    None,
    Collar,
    Bow,
    Santa,
    Cape,
}

impl Accessory {
    pub const ALL: [Accessory; 5] = [
        Accessory::None,
        Accessory::Collar,
        Accessory::Bow,
        Accessory::Santa,
        Accessory::Cape,
    ];
    pub fn raw(self) -> &'static str {
        match self {
            Accessory::None => "none",
            Accessory::Collar => "collar",
            Accessory::Bow => "bow",
            Accessory::Santa => "santa",
            Accessory::Cape => "cape",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Power {
    None,
    Lightning,
    Fire,
    Ice,
    Quake,
    Shadow,
    Stars,
}

impl Power {
    pub const ALL: [Power; 7] = [
        Power::None,
        Power::Lightning,
        Power::Fire,
        Power::Ice,
        Power::Quake,
        Power::Shadow,
        Power::Stars,
    ];
    pub fn raw(self) -> &'static str {
        match self {
            Power::None => "none",
            Power::Lightning => "lightning",
            Power::Fire => "fire",
            Power::Ice => "ice",
            Power::Quake => "quake",
            Power::Shadow => "shadow",
            Power::Stars => "stars",
        }
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Style {
    pub id: String,
    pub name: String,
    pub animal: Animal,
    pub pattern: Pattern,
    pub fur: String,
    pub fur2: String,
    pub eye: String,
    pub pupil: String,
    pub pupil_size: f32,
    pub eye_size: f32,
    pub outline: String,
    pub outline_width: f32,
    pub inner: String,
    pub nose: bool,
    pub accent: String,
    pub accessory: Accessory,
    pub accessory_color: String,
    pub chub: f32,
    pub head: f32,
    pub ears: f32,
    pub tail: f32,
    pub fluff: f32,
    pub word: String,
    pub emoji: String,
    #[serde(default)]
    pub image_file: Option<String>,
    #[serde(default)]
    pub hero: Option<Power>,
}

impl Default for Style {
    fn default() -> Self {
        Self {
            id: "midnight".into(),
            name: "Midnight".into(),
            animal: Animal::Cat,
            pattern: Pattern::Solid,
            fur: "050505".into(),
            fur2: "2A2A2A".into(),
            eye: "E5B437".into(),
            pupil: "050505".into(),
            pupil_size: 0.68,
            eye_size: 1.0,
            outline: "FAFAF7".into(),
            outline_width: 1.0,
            inner: "161616".into(),
            nose: false,
            accent: "E5B437".into(),
            accessory: Accessory::None,
            accessory_color: "D8392F".into(),
            chub: 1.0,
            head: 1.0,
            ears: 1.0,
            tail: 1.0,
            fluff: 1.0,
            word: "MEOW!".into(),
            emoji: "🐸".into(),
            image_file: None,
            hero: None,
        }
    }
}

impl Style {
    pub fn power(&self) -> Power {
        if self.animal == Animal::Picture {
            Power::None
        } else {
            self.hero.unwrap_or(Power::None)
        }
    }

    pub fn title(&self) -> String {
        if Self::is_builtin_id(&self.id) {
            let k = format!("style.{}", self.id);
            let t = tr(&k);
            if t != k {
                return t;
            }
        }
        self.name.clone()
    }

    #[allow(dead_code)]
    pub fn says(&self) -> String {
        if Self::is_builtin_id(&self.id) {
            let k = format!("says.{}", self.id);
            let t = tr(&k);
            if t != k {
                return t;
            }
        }
        self.word.clone()
    }

    pub fn is_builtin_id(id: &str) -> bool {
        Self::builtins().iter().any(|s| s.id == id)
    }

    pub fn builtins() -> Vec<Style> {
        let d = Style::default();
        vec![
            // 12 built-in characters
            Style { ..d.clone() },
            Style {
                id: "marmalade".into(),
                name: "Marmalade".into(),
                pattern: Pattern::Tabby,
                fur: "F08C2E".into(),
                fur2: "B9531A".into(),
                eye: "FFFFFF".into(),
                pupil: "1A1210".into(),
                pupil_size: 0.84,
                inner: "F6B07A".into(),
                ..d.clone()
            },
            Style {
                id: "tuxedo".into(),
                name: "Tuxedo".into(),
                pattern: Pattern::Tuxedo,
                fur: "17181C".into(),
                fur2: "FBFAF6".into(),
                eye: "8CCB5E".into(),
                pupil: "0B0B0B".into(),
                pupil_size: 0.7,
                outline: "D9DCE3".into(),
                inner: "E9A7A7".into(),
                nose: true,
                accessory: Accessory::Bow,
                ..d.clone()
            },
            Style {
                id: "calico".into(),
                name: "Calico".into(),
                pattern: Pattern::Patches,
                fur: "FBF5EA".into(),
                fur2: "E58A3A".into(),
                eye: "5B9E6B".into(),
                pupil: "171310".into(),
                pupil_size: 0.74,
                outline: "C9BBA6".into(),
                inner: "F2B6AC".into(),
                nose: true,
                ..d.clone()
            },
            Style {
                id: "siamese".into(),
                name: "Siamese".into(),
                pattern: Pattern::Points,
                fur: "EFE2CC".into(),
                fur2: "4A382F".into(),
                eye: "6FB6E8".into(),
                pupil: "14202B".into(),
                pupil_size: 0.62,
                inner: "6B5145".into(),
                ..d.clone()
            },
            Style {
                id: "smoke".into(),
                name: "Smoke".into(),
                pattern: Pattern::Tabby,
                fur: "8E97A3".into(),
                fur2: "59626F".into(),
                eye: "F2D24B".into(),
                pupil: "15181C".into(),
                pupil_size: 0.66,
                inner: "C8A3A6".into(),
                nose: true,
                accessory: Accessory::Collar,
                chub: 1.1,
                ..d.clone()
            },
            Style {
                id: "fox".into(),
                name: "Fox".into(),
                animal: Animal::Fox,
                pattern: Pattern::Tuxedo,
                fur: "E2642B".into(),
                fur2: "FFF6EA".into(),
                eye: "2A1712".into(),
                pupil: "1A0E0A".into(),
                pupil_size: 0.9,
                eye_size: 0.85,
                inner: "3A2019".into(),
                nose: true,
                ears: 1.05,
                tail: 1.05,
                fluff: 2.6,
                word: "YIP!".into(),
                ..d.clone()
            },
            Style {
                id: "bunny".into(),
                name: "Bunny".into(),
                animal: Animal::Bunny,
                pattern: Pattern::Solid,
                fur: "FFF9F3".into(),
                fur2: "F3DCD3".into(),
                eye: "3A2B2B".into(),
                pupil: "241919".into(),
                pupil_size: 0.9,
                outline: "D9C6BF".into(),
                inner: "F6B8BE".into(),
                nose: true,
                accent: "F08CA0".into(),
                word: "SQUEAK!".into(),
                ..d.clone()
            },
            Style {
                id: "bear".into(),
                name: "Bear".into(),
                animal: Animal::Bear,
                pattern: Pattern::Solid,
                fur: "8A5A3A".into(),
                fur2: "D9B48C".into(),
                eye: "20130C".into(),
                pupil: "160C07".into(),
                pupil_size: 0.9,
                eye_size: 0.8,
                inner: "D9B48C".into(),
                nose: true,
                chub: 1.18,
                word: "ROAR!".into(),
                ..d.clone()
            },
            Style {
                id: "puppy".into(),
                name: "Puppy".into(),
                animal: Animal::Dog,
                pattern: Pattern::Patches,
                fur: "FFF4E2".into(),
                fur2: "A86A3D".into(),
                eye: "2A1B12".into(),
                pupil: "1B110B".into(),
                pupil_size: 0.9,
                outline: "CDB79C".into(),
                inner: "A86A3D".into(),
                nose: true,
                accessory: Accessory::Collar,
                accessory_color: "3E8EDE".into(),
                word: "WOOF!".into(),
                ..d.clone()
            },
            Style {
                id: "santa".into(),
                name: "Santa Paws".into(),
                fur: "050505".into(),
                accessory: Accessory::Santa,
                ..d.clone()
            },
            Style {
                id: "frog".into(),
                name: "Emoji".into(),
                animal: Animal::Picture,
                word: "RIBBIT!".into(),
                emoji: "🐸".into(),
                ..d.clone()
            },
            // 6 superheroes
            Style {
                id: "voltpaw".into(),
                name: "Voltpaw".into(),
                animal: Animal::Cat,
                pattern: Pattern::Hood,
                fur: "FFD9A0".into(),
                fur2: "4B2A9B".into(),
                eye: "FFFFFF".into(),
                pupil: "1B1036".into(),
                pupil_size: 0.72,
                inner: "FFC83D".into(),
                nose: true,
                accent: "27C4F5".into(),
                accessory: Accessory::Cape,
                accessory_color: "FFC21F".into(),
                word: "ZAP!".into(),
                hero: Some(Power::Lightning),
                ..d.clone()
            },
            Style {
                id: "emberfox".into(),
                name: "Emberfox".into(),
                animal: Animal::Fox,
                pattern: Pattern::Suit,
                fur: "E2642B".into(),
                fur2: "2C2A33".into(),
                eye: "FFFFFF".into(),
                pupil: "1A0E0A".into(),
                pupil_size: 0.75,
                eye_size: 0.95,
                inner: "3A2019".into(),
                nose: true,
                accent: "FF7A1A".into(),
                accessory: Accessory::Cape,
                accessory_color: "E8352B".into(),
                ears: 1.05,
                tail: 1.05,
                fluff: 2.6,
                word: "FWOOSH!".into(),
                hero: Some(Power::Fire),
                ..d.clone()
            },
            Style {
                id: "frostbun".into(),
                name: "Frostbun".into(),
                animal: Animal::Bunny,
                pattern: Pattern::Suit,
                fur: "FFFFFF".into(),
                fur2: "3D8FD1".into(),
                eye: "FFFFFF".into(),
                pupil: "123A5E".into(),
                pupil_size: 0.78,
                outline: "D3E6F2".into(),
                inner: "A9DCF5".into(),
                nose: true,
                accent: "5BC4F0".into(),
                accessory: Accessory::Cape,
                accessory_color: "BFEAFB".into(),
                word: "BRRR!".into(),
                hero: Some(Power::Ice),
                ..d.clone()
            },
            Style {
                id: "bouldor".into(),
                name: "Bouldor".into(),
                animal: Animal::Bear,
                pattern: Pattern::Suit,
                fur: "A8704A".into(),
                fur2: "1F8A63".into(),
                eye: "FFFFFF".into(),
                pupil: "160C07".into(),
                pupil_size: 0.75,
                eye_size: 0.9,
                inner: "D9B48C".into(),
                nose: true,
                accent: "E0A03A".into(),
                accessory: Accessory::Cape,
                accessory_color: "E8702A".into(),
                chub: 1.24,
                word: "BOOM!".into(),
                hero: Some(Power::Quake),
                ..d.clone()
            },
            Style {
                id: "duskclaw".into(),
                name: "Duskclaw".into(),
                animal: Animal::Cat,
                pattern: Pattern::Hood,
                fur: "8D8797".into(),
                fur2: "1E1B2B".into(),
                eye: "7CF0B4".into(),
                pupil: "10131A".into(),
                pupil_size: 0.5,
                inner: "4A3F6B".into(),
                accent: "7A4FE0".into(),
                accessory: Accessory::Cape,
                accessory_color: "5038B0".into(),
                word: "POOF!".into(),
                hero: Some(Power::Shadow),
                ..d.clone()
            },
            Style {
                id: "novahound".into(),
                name: "Novahound".into(),
                animal: Animal::Dog,
                pattern: Pattern::Suit,
                fur: "FFF4E2".into(),
                fur2: "0F8B8D".into(),
                eye: "FFFFFF".into(),
                pupil: "1B110B".into(),
                pupil_size: 0.78,
                outline: "CDB79C".into(),
                inner: "A86A3D".into(),
                nose: true,
                accent: "FFC933".into(),
                accessory: Accessory::Cape,
                accessory_color: "F0569A".into(),
                word: "TA-DA!".into(),
                hero: Some(Power::Stars),
                ..d
            },
        ]
    }

    pub fn random() -> Style {
        let mut rng = rand::thread_rng();
        let furs = [
            "050505", "F08C2E", "E2642B", "8E97A3", "EFE2CC", "FFF4E2", "8A5A3A", "FBF5EA",
            "4B2A9B", "2C2A33", "3D8FD1",
        ];
        let eyes = ["E5B437", "8CCB5E", "6FB6E8", "F2D24B", "7CF0B4", "FFFFFF", "2A1712"];
        let accs = ["D8392F", "3E8EDE", "FFC21F", "E8352B", "F0569A", "27C4F5", "7A4FE0"];
        let animal = Animal::ALL[rng.gen_range(0..5)]; // skip picture
        let pattern = Pattern::ALL[rng.gen_range(0..Pattern::ALL.len())];
        let accessory = Accessory::ALL[rng.gen_range(0..Accessory::ALL.len())];
        Style {
            id: format!("rand-{}", rng.gen::<u64>()),
            name: "Surprise".into(),
            animal,
            pattern,
            fur: furs[rng.gen_range(0..furs.len())].into(),
            fur2: furs[rng.gen_range(0..furs.len())].into(),
            eye: eyes[rng.gen_range(0..eyes.len())].into(),
            pupil: "111111".into(),
            pupil_size: rng.gen_range(0.55..0.9),
            eye_size: rng.gen_range(0.85..1.15),
            outline: "FAFAF7".into(),
            outline_width: 1.0,
            inner: "E9A7A7".into(),
            nose: rng.gen_bool(0.6),
            accent: accs[rng.gen_range(0..accs.len())].into(),
            accessory,
            accessory_color: accs[rng.gen_range(0..accs.len())].into(),
            chub: rng.gen_range(0.9..1.25),
            head: rng.gen_range(0.9..1.12),
            ears: rng.gen_range(0.9..1.18),
            tail: rng.gen_range(0.9..1.2),
            fluff: rng.gen_range(0.9..2.2),
            word: animal.default_word().into(),
            emoji: "🐱".into(),
            image_file: None,
            hero: None,
        }
    }
}
