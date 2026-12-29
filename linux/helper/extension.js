import Clutter from 'gi://Clutter';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

const app = 'io.github.brocketdesign.CatCursor.Pointer';

export default class CatPointer extends Extension {
    enable() {
        this.watch = Gio.bus_watch_name(Gio.BusType.SESSION, app, Gio.BusNameWatcherFlags.NONE,
            (bus, name, owner) => {
                this.stop();
                let previous = null;
                const sample = () => {
                    const [x, y, mods] = global.get_pointer();
                    const monitor = global.display.get_current_monitor();
                    if (monitor < 0)
                        return GLib.SOURCE_CONTINUE;
                    const {x: left, y: top, width, height} = global.display.get_monitor_geometry(monitor);
                    const data = [x, y, left, top, width, height, global.stage.width, global.stage.height,
                        Boolean(mods & Clutter.ModifierType.BUTTON1_MASK), global.display.get_monitor_in_fullscreen(monitor)];
                    if (!previous || data.some((v, i) => v !== previous[i])) {
                        bus.emit_signal(owner, '/Pointer', app, 'Motion', new GLib.Variant('(iiiiiiiibb)', data));
                        previous = data;
                    }
                    return GLib.SOURCE_CONTINUE;
                };
                sample();
                this.timer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 16, sample);
            }, () => this.stop());
    }

    stop() {
        if (this.timer) {
            GLib.Source.remove(this.timer);
            this.timer = 0;
        }
    }

    disable() {
        if (this.timer)
            Gio.DBus.session.emit_signal(app, '/Pointer', app, 'Stopped', null);
        Gio.bus_unwatch_name(this.watch);
        this.stop();
    }
}
