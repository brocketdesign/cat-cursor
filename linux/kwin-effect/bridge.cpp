// SPDX-License-Identifier: MIT
#include <effect/effect.h>
#include <effect/effecthandler.h>
#include <input.h>
#include <input_event.h>
#include <input_event_spy.h>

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
    QString owner;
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
                });
        connect(KWin::effects, &KWin::EffectsHandler::screenLockingChanged, this,
                [this](bool locked) { if (locked) stopLease(); });
        registered = QDBusConnection::sessionBus().registerObject(objectPath, this, QDBusConnection::ExportScriptableSlots);
    }
    ~CatCursorBridge() override {
        stopLease();
        if (registered) QDBusConnection::sessionBus().unregisterObject(objectPath);
    }
    bool isActive() const override { return false; } // No compositor drawing hooks.

public slots:
    Q_SCRIPTABLE bool renew(bool replace) {
        const auto caller = senderOwner();
        if (caller.isEmpty() || KWin::effects->isScreenLocked() || !registered)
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
