// SPDX-License-Identifier: MIT
#include <effect/effect.h>
#include <effect/effecthandler.h>
#include <input.h>
#include <input_event.h>
#include <input_event_spy.h>
#include <scene/imageitem.h>
#include <scene/workspacescene.h>
#include <QDBusUnixFileDescriptor>
#include <QPainter>
#include <sys/mman.h>
#include <sys/stat.h>
#include <fcntl.h>
#include <cmath>
#include "../src/frameprotocol.h"

#include <QDBusConnection>
#include <QDBusConnectionInterface>
#include <QDBusContext>
#include <QDBusMessage>
#include <QDBusReply>
#include <QDBusServiceWatcher>
#include <QTimer>
#include <memory>

namespace {
constexpr auto appName = "local.CatCursor";
constexpr auto objectPath = "/CatCursorBridge";
constexpr auto interfaceName = "local.CatCursor.KWinBridge";
}

// This optional effect never grabs, filters or records input. It receives only
// mouse button and wheel events while the graphical Cat Cursor owns a live lease.
class CatCursorBridge final : public KWin::Effect, protected QDBusContext {
    Q_OBJECT
    Q_CLASSINFO("D-Bus Interface", "local.CatCursor.KWinBridge")
    class Mouse final : public KWin::InputEventSpy {
        CatCursorBridge &bridge;
    public:
        explicit Mouse(CatCursorBridge &b) : bridge(b) { KWin::input()->installInputEventSpy(this); }
        void pointerButton(KWin::PointerButtonEvent *event) override {
            if (event->button != Qt::LeftButton && event->button != Qt::RightButton)
                return;
            const bool right = event->button == Qt::RightButton;
            const bool pressed = event->state == KWin::PointerButtonState::Pressed;
            bridge.sendReaction(right ? (pressed ? "right-down" : "right-up")
                                      : (pressed ? "left-down" : "left-up"));
        }
        void pointerAxis(KWin::PointerAxisEvent *event) override {
            if (!qFuzzyIsNull(event->delta)) bridge.sendReaction("scroll");
        }
    };
    QTimer watchdog;
    QDBusServiceWatcher watcher;
    std::unique_ptr<Mouse> mouse;
    QString owner, bufferOwner;
    void *buffer = MAP_FAILED;
    std::unique_ptr<KWin::ImageItem> sprite, yarn;
    void clearBuffer() {
        if (buffer != MAP_FAILED) munmap(buffer, CursorFrame::capacity);
        buffer = MAP_FAILED;
        bufferOwner.clear();
    }
    void updateYarn(bool enabled, QPointF center) {
        if (!enabled) { yarn.reset(); return; }
        if (!yarn) {
            QImage image(34, 34, QImage::Format_ARGB32_Premultiplied);
            image.fill(Qt::transparent);
            QPainter painter(&image);
            painter.setRenderHint(QPainter::Antialiasing);
            painter.setPen(QPen(QColor("#973353"), 2));
            painter.setBrush(QColor("#ff83a0"));
            painter.drawEllipse(QPointF(17,17), 13, 13);
            for (int i=-1; i<=1; ++i) painter.drawEllipse(QPointF(17+i*3,17), 6, 11);
            painter.end();
            yarn = std::make_unique<KWin::ImageItem>(KWin::effects->scene()->overlayItem());
            yarn->setImage(image);
            yarn->setSize(image.size());
            yarn->setZ(1);
        }
        yarn->setPosition(center-QPointF(17,17));
    }
    bool hidden = false;
    bool registered = false;

    QString senderOwner() const {
        if (!calledFromDBus()) return {};
        auto iface = QDBusConnection::sessionBus().interface();
        if (!iface) return {};
        const QDBusReply<QString> serviceOwner = iface->serviceOwner(appName);
        return serviceOwner.isValid() && message().service() == serviceOwner.value() ? serviceOwner.value() : QString{};
    }
    void setHidden(bool hide) {
        if (hide == hidden) return;
        if (hide) KWin::effects->hideCursor();
        else KWin::effects->showCursor();
        hidden = hide;
    }
    void stopLease() {
        watchdog.stop();
        mouse.reset();
        sprite.reset();
        yarn.reset();
        setHidden(false);
        owner.clear();
    }
    void sendReaction(const QString &reaction) {
        if (owner.isEmpty() || KWin::effects->isScreenLocked())
            return;
        auto signal = QDBusMessage::createTargetedSignal(owner, objectPath, interfaceName, "reaction");
        signal << reaction;
        QDBusConnection::sessionBus().send(signal);
    }

public:
    CatCursorBridge() : watcher(appName, QDBusConnection::sessionBus(), QDBusServiceWatcher::WatchForOwnerChange, this) {
        watchdog.setSingleShot(true);
        watchdog.setInterval(1800);
        connect(&watchdog, &QTimer::timeout, this, [this] { stopLease(); });
        connect(&watcher, &QDBusServiceWatcher::serviceOwnerChanged, this,
                [this](const QString &, const QString &previous, const QString &next) {
                    if (!owner.isEmpty() && previous == owner && next != owner) stopLease();
                    if (!bufferOwner.isEmpty() && previous == bufferOwner && next != bufferOwner) clearBuffer();
                });
        connect(KWin::effects, &KWin::EffectsHandler::screenLockingChanged, this,
                [this](bool locked) { if (locked) stopLease(); });
        registered = QDBusConnection::sessionBus().registerObject(objectPath, this, QDBusConnection::ExportScriptableSlots);
    }
    ~CatCursorBridge() override {
        stopLease();
        clearBuffer();
        if (registered) QDBusConnection::sessionBus().unregisterObject(objectPath);
    }
    bool isActive() const override { return bool(sprite); } // scene overlay items drive damage.

public slots:
    Q_SCRIPTABLE int protocol() const { return CursorFrame::protocol; }
    Q_SCRIPTABLE bool beginFrames(const QDBusUnixFileDescriptor &fd) {
        const auto caller = senderOwner();
        if (caller.isEmpty() || !fd.isValid()) return false;
        struct stat st {};
        const int descriptor = fd.fileDescriptor();
        if (fstat(descriptor, &st) != 0 || st.st_size != qint64(CursorFrame::capacity))
            return false;
        const int seals = fcntl(descriptor, F_GET_SEALS);
        if (seals < 0 || (seals & (F_SEAL_SHRINK | F_SEAL_GROW)) != (F_SEAL_SHRINK | F_SEAL_GROW))
            return false; // Prevent SIGBUS from a resized file in the compositor.
        void *next = mmap(nullptr, CursorFrame::capacity, PROT_READ, MAP_SHARED, descriptor, 0);
        if (next == MAP_FAILED) return false;
        stopLease();
        clearBuffer();
        buffer = next;
        bufferOwner = caller;
        return true;
    }
    Q_SCRIPTABLE bool submitFrame(int w, int h, double x, double y, double dpr,
                                 bool replace, bool showYarn, double ballX, double ballY) {
        const auto caller = senderOwner();
        if (caller.isEmpty() || caller != bufferOwner || buffer == MAP_FAILED ||
            KWin::effects->isScreenLocked() || w < 1 || h < 1 ||
            w > CursorFrame::maxDimension || h > CursorFrame::maxDimension ||
            !std::isfinite(x) || !std::isfinite(y) || !std::isfinite(dpr) ||
            !std::isfinite(ballX) || !std::isfinite(ballY) || dpr < 1 || dpr > 2 ||
            std::abs(x)>100000 || std::abs(y)>100000 || std::abs(ballX)>100000 || std::abs(ballY)>100000)
            return false;
        auto scene = KWin::effects->scene();
        if (!scene || !scene->overlayItem()) return false;
        // The sender does not write again before the reply. Copy into KWin-owned memory
        // before returning, then only the compositor's normal image item renders it.
        QImage pixels(static_cast<const uchar *>(buffer), w, h, w*4, QImage::Format_ARGB32_Premultiplied);
        QImage copy = pixels.copy();
        if (copy.isNull()) return false;
        if (!sprite) {
            sprite = std::make_unique<KWin::ImageItem>(scene->overlayItem());
            sprite->setZ(2);
        }
        sprite->setImage(copy);
        sprite->setSize(QSizeF(w/dpr,h/dpr));
        sprite->setPosition(QPointF(x,y));
        updateYarn(showYarn, QPointF(ballX,ballY));
        owner = caller;
        if (!mouse && KWin::input()) mouse = std::make_unique<Mouse>(*this);
        // Do not hide the real pointer before a valid visible sprite was provided.
        setHidden(replace);
        watchdog.start();
        return true;
    }
    Q_SCRIPTABLE bool renew(bool replace) {
        const auto caller = senderOwner();
        if (caller.isEmpty() || KWin::effects->isScreenLocked() || !registered || !sprite || caller != bufferOwner)
            return false;
        if (!owner.isEmpty() && owner != caller)
            stopLease();
        owner = caller;
        if (!mouse && KWin::input()) mouse = std::make_unique<Mouse>(*this);
        setHidden(replace);
        watchdog.start();
        return true;
    }
    Q_SCRIPTABLE bool release() {
        const auto caller = senderOwner();
        if (caller.isEmpty() || caller != owner) return false;
        stopLease();
        return true;
    }
    Q_SCRIPTABLE bool replacing() const { return hidden; }
};

KWIN_EFFECT_FACTORY_ENABLED(CatCursorBridge, "metadata.json", return false;)
#include "bridge.moc"
