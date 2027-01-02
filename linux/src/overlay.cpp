#include "overlay.h"
#include "draw.h"
#include <LayerShellQt/Window>
#include <QCoreApplication>
#include <QDir>
#include <QPaintEvent>
#include <QScreen>
#include <QSocketNotifier>
#include <fcntl.h>
#include <linux/input.h>
#include <unistd.h>

/** @brief Subscribe to mouse events and ask Hyprland for accelerated coordinates. */
Overlay::Overlay(Backend &backend) : model(backend) {
    clock.start();
    if (!kde) {
    auto fmt = format();
    fmt.setAlphaBufferSize(8);
    setFormat(fmt);
    setFlags(Qt::FramelessWindowHint | Qt::WindowTransparentForInput | Qt::WindowDoesNotAcceptFocus);
    using Layer = LayerShellQt::Window;
    auto layer = Layer::get(this);
    layer->setScope("catcursor");
    layer->setLayer(Layer::LayerOverlay);
    layer->setExclusiveZone(-1);
    layer->setKeyboardInteractivity(Layer::KeyboardInteractivityNone);
    layer->setAnchors(
        Layer::Anchors{Layer::AnchorLeft, Layer::AnchorRight, Layer::AnchorTop, Layer::AnchorBottom});
    }
    resize(screen()->size());
    if (kde) {
        if (!KWinCursorSource::bridgeAvailable()) {
            qWarning("KDE requires the current native effect; no transparent fullscreen window will be opened.");
            return;
        }
        kwin = std::make_unique<KWinCursorSource>(this);
        connect(kwin.get(), &KWinCursorSource::moved, this, [this](QPointF p) {
            updatePosition(p - screen()->geometry().topLeft());
            if (model.active() && timer.interval() != 16)
                timer.start(16);
        });
        connect(kwin.get(), &KWinCursorSource::mouseReaction, this, [this](const QString &reaction) {
            if (!model.active() || !motion.ready) return;
            if (reaction == "scroll") {
                motion.roll = now();
                play("roll");
                return;
            }
            const bool pressed = reaction.endsWith("-down");
            motion.right = reaction.startsWith("right");
            motion.held = pressed;
            motion.grabbed = pressed && model.data().value("yarn").toBool() &&
                             QLineF(motion.pos, motion.ball).length() < 20;
            if (pressed) {
                if (now() - motion.tap < .28) model.speak();
                else play(motion.right ? "tap2" : "tap");
                motion.tap = now();
            }
            if (timer.interval() != 16) timer.start(16);
        });
        connect(kwin.get(), &KWinCursorSource::frameAccepted, this, [this](bool ok) {
            if (ok) ++paintedFrames;
            else if (kwin) kwin->release();
        });
        if (!kwin->start())
            qFatal("event=kwin_cursor_source_failed");
    } else {
    QString path = qEnvironmentVariable("XDG_RUNTIME_DIR") + "/hypr/" +
                   qEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE");
    socketPath = path + "/.socket.sock";
    connect(&ipc, &QLocalSocket::connected, this, [this] { ipc.write("/cursorpos"); });
    connect(&ipc, &QLocalSocket::readyRead, this, [this] { reply += ipc.readAll(); });
    connect(&ipc, &QLocalSocket::errorOccurred, this, [this](auto error) {
        if (error != QLocalSocket::PeerClosedError) {
            qCritical() << "event=cursor_ipc_failed" << ipc.errorString();
            QCoreApplication::exit(1);
        }
    });
    connect(&ipc, &QLocalSocket::disconnected, this, [this] {
        pending = false;
        auto parts = reply.trimmed().split(',');
        bool okX = false, okY = false;
        int x = parts.value(0).toInt(&okX), y = parts.value(1).toInt(&okY);
        if (!okX || !okY) {
            qCritical() << "event=invalid_position" << reply;
            QCoreApplication::exit(1);
            return;
        }
        updatePosition({double(x), double(y)});
    });
    connect(&events, &QLocalSocket::readyRead, this, [this] {
        while (events.canReadLine()) {
            const auto line = events.readLine();
            if (line.startsWith("openwindow>>"))
                motion.sit = now();
            // A config reload restores the compositor's own cursor settings.
            if (line.startsWith("configreloaded>>") && replacing)
                setReplacement(false);
        }
    });
    events.connectToServer(path + "/.socket2.sock");
    }
    // Listen only for output volume changes; never open a keyboard device.
    connect(&volumeEvents, &QProcess::readyReadStandardOutput, this, [this] {
        while (volumeEvents.canReadLine()) {
            if (volumeEvents.readLine().contains("change' on sink #") && model.active() &&
                now() - volumeChange > .3) {
                volumeChange = now();
                model.speak();
            }
        }
    });
    auto env = QProcessEnvironment::systemEnvironment();
    env.insert("LC_ALL", "C");
    volumeEvents.setProcessEnvironment(env);
    volumeEvents.start("/usr/bin/pactl", {"subscribe"});
    guard.setProcessChannelMode(QProcess::ForwardedChannels);
    connect(&guard, &QProcess::finished, this, [this](int code, QProcess::ExitStatus status) {
        if (replacing || code != 0 || status != QProcess::NormalExit) {
            qCritical("event=pointer_guard_failed code=%d", code);
            QCoreApplication::exit(1);
        }
    });
    connect(&guard, &QProcess::errorOccurred, this, [](auto error) {
        qCritical() << "event=pointer_guard_error" << error;
        QCoreApplication::exit(1);
    });
    QDir mice("/dev/input/by-id");
    const auto files = mice.entryList({"*-event-mouse"}, QDir::System | QDir::Files);
    if (!kde && files.empty())
        qFatal("event=no_mouse");
    for (const auto &name : (kde ? QStringList{} : files)) {
        int fd = ::open(QFile::encodeName(mice.filePath(name)), O_NONBLOCK | O_RDONLY | O_CLOEXEC);
        auto device = new QFile(this);
        if (fd < 0 ||
            !device->open(fd, QIODevice::ReadOnly | QIODevice::Unbuffered, QFileDevice::AutoCloseHandle))
            qFatal("event=mouse_open_failed device=%s", qPrintable(name));
        auto notifier = new QSocketNotifier(fd, QSocketNotifier::Read, this);
        connect(notifier, &QSocketNotifier::activated, this, [this, device] { mouse(device); });
    }
    connect(&model, &Backend::meow, this, [this] {
        motion.voice = now();
        play("voice-" + model.data().value("animal").toString());
    });
    connect(&model, &Backend::changed, this, [this] {
        if (!model.active() || !model.data().value("replace").toBool())
            setReplacement(false);
        if (!kde) setVisible(model.active());
        if (model.active()) {
            dirty = true;
            timer.start(16);
        } else {
            timer.stop();
            motion.held = motion.grabbed = false;
        }
        if (!model.data().value("yarn").toBool())
            motion.grabbed = false;
        for (auto sound : sounds)
            sound->setVolume(model.data().value("volume").toFloat() / 100);
    });
    motion.ball = {width() * .5, height() * .4};
    connect(&timer, &QTimer::timeout, this, &Overlay::tick);
    timer.setTimerType(Qt::PreciseTimer);
    timer.start(16);
    if (!kde) show();
    qInfo("event=overlay_started backend=%s", kde ? "kwin" : "hyprland");
}
/** @brief Keep the recovery process outside the application's systemd unit.
 * The pipe closes on a crash. A missed heartbeat covers a frozen GUI too.
 */
void Overlay::setReplacement(bool enable) {
    if (kde) {
        if (kwin && !enable) kwin->release();
        return;
    }
    if (replacing == enable)
        return;
    replacing = enable;
    if (enable) {
        const QString script = QStringLiteral(R"SH(
set -eu
hyprctl getoption cursor:invisible | grep -q '^bool: false$' || exit 2
trap 'hyprctl eval "hl.config({cursor={invisible=false}})"' EXIT
trap 'exit 1' TERM HUP INT
hyprctl eval 'hl.config({cursor={invisible=true}})'
while read -rt 3 beat; do
    [[ "$beat" == stop ]] && exit 0
done
exit 3
)SH");
        guard.start(
            "/usr/bin/systemd-run",
            {"--user", "--pipe", "--wait", "--quiet", "--collect", "--expand-environment=no",
             "--setenv=HYPRLAND_INSTANCE_SIGNATURE=" + qEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"),
             "/usr/bin/bash", "-c", script});
        heartbeat = -1;
    } else {
        guard.write("stop\n");
        guard.closeWriteChannel();
        if (guard.state() != QProcess::NotRunning && !guard.waitForFinished(2000))
            qCritical("event=pointer_restore_timeout");
    }
}
/** @brief Stop helper processes on normal shutdown. */
Overlay::~Overlay() {
    setReplacement(false);
    volumeEvents.terminate();
    if (volumeEvents.state() != QProcess::NotRunning)
        volumeEvents.waitForFinished(1000);
}
/** @brief Coalesce many physical reports into one compositor request per frame. */
void Overlay::query() {
    if (kde)
        return;
    // Compositor warps can move the pointer without a physical mouse report.
    if ((!dirty && now() - lastQuery < .4) || pending)
        return;
    lastQuery = now();
    dirty = false;
    pending = true;
    reply.clear();
    ipc.connectToServer(socketPath);
}
/** @brief React to clicks and scrolling without grabbing the device. */
void Overlay::mouse(QFile *device) {
    input_event e[64];
    auto bytes = ::read(device->handle(), e, sizeof e);
    if (bytes < 0 && errno == EAGAIN)
        return;
    if (bytes <= 0) {
        qCritical("event=mouse_disconnected");
        QCoreApplication::exit(1);
        return;
    }
    if (!model.active())
        return;
    if (timer.interval() != 16)
        timer.start(16);
    for (int i = 0; i < int(bytes / sizeof(input_event)); ++i) {
        auto ev = e[i];
        if (ev.type == EV_REL) {
            dirty = true;
            if (now() - lastQuery >= .012)
                query();
            if (ev.code == REL_WHEEL) {
                motion.roll = now();
                play("roll");
            }
        }
        if (ev.type != EV_KEY || (ev.code != BTN_LEFT && ev.code != BTN_RIGHT))
            continue;
        motion.held = ev.value;
        motion.right = ev.code == BTN_RIGHT;
        motion.grabbed = motion.held && model.data().value("yarn").toBool() &&
                         QLineF(motion.pos, motion.ball).length() < 20;
        if (ev.value) {
            if (now() - motion.tap < .28)
                model.speak();
            else
                play(motion.right ? "tap2" : "tap");
            motion.tap = now();
        }
    }
}
/** @brief Load effects only after sound has been enabled. */
void Overlay::play(QString name) {
    float volume = model.data().value("volume").toFloat() / 100;
    if (!volume || now() - lastSound < .07)
        return;
    lastSound = now();
    if (!sounds.contains(name)) {
        auto sound = new QSoundEffect(this);
        sounds[name] = sound;
        sound->setSource(QUrl("qrc:/" + name + ".wav"));
        sound->setVolume(volume);
    }
    sounds[name]->play();
}
/** @brief Damage only the previous and current sprite bounds. */
void Overlay::tick() {
    query();
    if (!motion.ready)
        return;
    double t = now();
    auto settings = model.data();
    if (!kde && isExposed() && settings.value("replace").toBool())
        setReplacement(true);
    if (replacing && t - heartbeat > .5 && (!pending || t - lastQuery < .5)) {
        guard.write("alive\n");
        heartbeat = t;
    }
    bool yarn = settings.value("yarn").toBool();
    if (yarn && !motion.grabbed)
        motion.bounce({double(width()), double(height())}, std::min(.04, t - frame));
    frame = t;
    const bool movingYarn = yarn && (motion.grabbed || QLineF(QPointF(),motion.speed).length() > 1.0);
    int interval = (t - std::max({motion.last, motion.tap, motion.roll, motion.voice}) > 2 && !movingYarn) ? 80 : 16;
    if (timer.interval() != interval)
        timer.start(interval);
    if (kde) {
        if (kwin && kwin->canSubmit()) submitSprite(settings);
        return;
    }
    int r = settings.value("size").toInt() * 2;
    QRect area(motion.pos.toPoint() - QPoint(r, r), QSize(2 * r, 2 * r));
    if (yarn)
        area = area.united(QRect(motion.ball.toPoint() - QPoint(17, 17), QSize(34, 34)));
    update(previous.united(area).intersected(QRect(QPoint(), size())));
    previous = area;
}
/** @brief Clear stale pixels even when the character moves across the output. */
void Overlay::paintEvent(QPaintEvent *event) {
    QPainter p(this);
    p.setCompositionMode(QPainter::CompositionMode_Source);
    p.fillRect(event->rect(), Qt::transparent);
    if (!motion.ready)
        return;
    p.setCompositionMode(QPainter::CompositionMode_SourceOver);
    p.setRenderHint(QPainter::Antialiasing);
    auto s = model.data();
    if (s.value("yarn").toBool()) {
        p.setPen(QPen(QColor("#973353"), 2));
        p.setBrush(QColor("#ff83a0"));
        p.drawEllipse(motion.ball, 13, 13);
        for (int i = -1; i <= 1; ++i)
            p.drawEllipse(motion.ball + QPointF(i * 3, 0), 6, 11);
    }
    double scale = s.value("size").toDouble() / 64;
    p.translate(motion.pos);
    if (kde && !s.value("replace").toBool()) p.translate(16, 18);
    if (s.value("replace").toBool()) {
        // A contrasting paw pad marks the exact hotspot during every pose.
        p.setPen(QPen(Qt::white, 1.4));
        p.setBrush(Qt::black);
        p.drawEllipse(QPointF(), 1.8, 1.8);
    }
    p.scale(scale, scale);
    if (s.value("animal") == "picture")
        p.translate(18, -21);
    drawPet(p, s, motion, frame);
    ++paintedFrames;
}

void Overlay::updatePosition(QPointF position) {
    if (kde && !QRectF(QPointF(0, 0), QSizeF(size())).contains(position)) {
        motion.ready = false;
        if (kwin) kwin->release();
        if (!kde) update();
        return;
    }
    const double before = motion.dizzy, happy = motion.happy;
    const bool first = !motion.ready;
    motion.move(position, now());
    if (first && kde)
        qInfo("event=kwin_cursor_sample_received");
    if (!model.active()) return;
    if (motion.dizzy != before) play("fall");
    else if (motion.happy != happy && now() - happy > 1) play("purr");
    if (motion.grabbed) {
        motion.ball = motion.pos;
        motion.speed = motion.velocity * 38;
    }
}

void Overlay::submitSprite(const QVariantMap &s) {
    const double scale = std::clamp(s.value("size").toDouble(),24.0,140.0) / 64.0;
    const double dpr = std::clamp(screen()->devicePixelRatio(),1.0,2.0);
    const int radius = int(std::ceil(118*scale))+20;
    const int pixels = int(std::ceil(2*radius*dpr));
    if (spriteImage.size() != QSize(pixels,pixels)) {
        spriteImage=QImage(pixels,pixels,QImage::Format_ARGB32_Premultiplied);
        spriteImage.setDevicePixelRatio(dpr);
    }
    spriteImage.fill(Qt::transparent);
    QPainter p(&spriteImage);
    p.setRenderHint(QPainter::Antialiasing);
    p.translate(radius,radius);
    if (s.value("replace").toBool()) {
        p.setPen(QPen(Qt::white,1.4));
        p.setBrush(Qt::black);
        p.drawEllipse(QPointF(),1.8,1.8);
    } else {
        p.translate(16,18);
    }
    p.scale(scale,scale);
    if (s.value("animal") == "picture") p.translate(18,-21);
    motion.viewportWidth = width();
    drawPet(p,s,motion,frame);
    p.end();
    int left=pixels, top=pixels, right=-1, bottom=-1;
    for(int y=0;y<pixels;++y) {
        const auto row = reinterpret_cast<const QRgb*>(spriteImage.constScanLine(y));
        for(int x=0;x<pixels;++x) if(qAlpha(row[x])) {
            left=std::min(left,x); right=std::max(right,x);
            top=std::min(top,y); bottom=std::max(bottom,y);
        }
    }
    if (right<left || bottom<top) return;
    const QRect bounds(QPoint(left,top),QPoint(right,bottom));
    const QPointF screenOrigin = screen()->geometry().topLeft();
    const QPointF origin = screenOrigin+motion.pos-QPointF(radius,radius)+QPointF(left/dpr,top/dpr);
    kwin->submit(spriteImage,bounds,origin,dpr,s.value("replace").toBool(),s.value("yarn").toBool(),screenOrigin+motion.ball);
}
