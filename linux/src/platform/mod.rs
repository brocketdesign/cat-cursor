pub mod evdev_input;
pub mod wayland;
pub mod x11;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Backend {
    Auto,
    Wayland,
    X11,
}

impl Backend {
    pub fn resolve(self) -> Backend {
        match self {
            Backend::Wayland => Backend::Wayland,
            Backend::X11 => Backend::X11,
            Backend::Auto => {
                if std::env::var_os("WAYLAND_DISPLAY").is_some() {
                    Backend::Wayland
                } else {
                    Backend::X11
                }
            }
        }
    }
}
