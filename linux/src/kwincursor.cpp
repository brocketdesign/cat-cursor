#include "kwincursor.h"
#include <QDBusConnection>
#include <QDBusConnectionInterface>
#include <QDBusInterface>
#include <QDBusMessage>
#include <QDBusReply>
#include <QFile>
#include <QDebug>
#include <cmath>
#include <QDBusUnixFileDescriptor>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <sys/mman.h>
#include <unistd.h>
#include <fcntl.h>
#include <cstring>

namespace {
constexpr auto service = "org.kde.KWin";
constexpr auto scriptName = "catcursor-session-pointer";
constexpr auto scriptPath = "/Scripting";
constexpr auto scriptInterface = "org.kde.kwin.Scripting";
constexpr auto pointerPath = "/Pointer";
constexpr auto bridgePath = "/CatCursorBridge";
constexpr auto bridgeInterface = "local.CatCursor.KWinBridge";
constexpr char script[] = R"JS(
var pending = false;
var latest = "";
var sent = "";
function sendLatest() {
    if (pending || latest === sent) return;
    pending = true;
    sent = latest;
    callDBus("local.CatCursor", "/Pointer", "local.CatCursor.Pointer", "sample", sent,
        function(accepted) {
            if (!accepted) return;
            pending = false;
            sendLatest();
        });
}
function updatePosition() {
    var pos = workspace.cursorPos;
    latest = String(pos.x) + "," + String(pos.y);
    sendLatest();
}
workspace.cursorPosChanged.connect(updatePosition);
updatePosition();
)JS";
}

KWinCursorSource::KWinCursorSource(QObject *parent) : QObject(parent) {}
bool KWinCursorSource::isKDE() {
    return qEnvironmentVariable("XDG_SESSION_TYPE").compare("wayland", Qt::CaseInsensitive) == 0
        && qEnvironmentVariable("XDG_CURRENT_DESKTOP").split(':').contains("KDE", Qt::CaseInsensitive);
}

bool KWinCursorSource::bridgeAvailable() {
    if (!isKDE()) return false;
    QDBusInterface bridge(service, bridgePath, bridgeInterface);
    bridge.setTimeout(500);
    if (!bridge.isValid()) return false;
    const QDBusReply<int> version = bridge.call("protocol");
    return version.isValid() && version.value() == CursorFrame::protocol;
}

bool KWinCursorSource::start() {
    auto bus = QDBusConnection::sessionBus();
    if (!directory.isValid() || !bus.isConnected() || !bus.interface())
        return false;
    const QDBusReply<QString> owner = bus.interface()->serviceOwner(service);
    if (!owner.isValid() || owner.value().isEmpty())
        return false;
    kwinOwner = owner.value();
    nativeBridge = bridgeAvailable();
    if (nativeBridge && !bus.connect(kwinOwner, bridgePath, bridgeInterface, "reaction",
                                     this, SLOT(receiveReaction(QString))))
        nativeBridge = false;
    if (!nativeBridge || !beginFrames()) return false;
    if (!bus.registerObject(pointerPath, this, QDBusConnection::ExportScriptableSlots))
        return false;
    registered = true;
    const auto path = directory.filePath("cursor.js");
    QFile file(path);
    if (!file.open(QIODevice::WriteOnly) || file.write(script) != qint64(sizeof(script) - 1))
        return false;
    file.close();
    QDBusInterface scripting(service, scriptPath, scriptInterface, bus);
    scripting.setTimeout(2000);
    if (!scripting.isValid())
        return false;
    // Clear only our own temporary script if a previous instance crashed.
    const QDBusReply<bool> active = scripting.call("isScriptLoaded", scriptName);
    if (active.isValid() && active.value()) {
        const QDBusReply<bool> removed = scripting.call("unloadScript", scriptName);
        if (!removed.isValid() || !removed.value())
            return false;
    }
    const QDBusReply<int> id = scripting.call("loadScript", path, scriptName);
    if (!id.isValid() || id.value() < 0) {
        qWarning() << "KWin cursor script load failed" << id.error().name();
        return false;
    }
    loaded = true;
    QDBusInterface instance(service, QString("/Scripting/Script%1").arg(id.value()), "org.kde.kwin.Script", bus);
    instance.setTimeout(2000);
    const auto reply = instance.call("run");
    if (reply.type() == QDBusMessage::ErrorMessage) {
        qWarning() << "KWin cursor script start failed" << reply.errorName();
        return false;
    }
    qInfo("event=kwin_cursor_source_started");
    return true;
}

KWinCursorSource::~KWinCursorSource() {
    release();
    if (frameBuffer) munmap(frameBuffer, CursorFrame::capacity);
    if (frameFd >= 0) close(frameFd);
    if (loaded) {
        QDBusInterface scripting(service, scriptPath, scriptInterface);
        scripting.setTimeout(1500);
        scripting.call("unloadScript", scriptName);
    }
    if (registered)
        QDBusConnection::sessionBus().unregisterObject(pointerPath);
}

bool KWinCursorSource::sample(const QString &position) {
    // Accept only the KWin process which owns the well-known service.
    if (!calledFromDBus() || message().service() != kwinOwner || position.size() > 96)
        return false;
    const auto parts = position.split(',');
    if (parts.size() != 2)
        return false;
    bool okX = false, okY = false;
    const double x = parts[0].toDouble(&okX), y = parts[1].toDouble(&okY);
    if (!okX || !okY || !std::isfinite(x) || !std::isfinite(y))
        return false;
    emit moved(QPointF(x, y));
    return true;
}

void KWinCursorSource::renew(bool replace) {
    if (!nativeBridge) return;
    auto message = QDBusMessage::createMethodCall(kwinOwner, bridgePath, bridgeInterface, "renew");
    message << replace;
    QDBusConnection::sessionBus().asyncCall(message, 1000);
}

void KWinCursorSource::release() {
    if (!nativeBridge) return;
    auto message = QDBusMessage::createMethodCall(kwinOwner, bridgePath, bridgeInterface, "release");
    QDBusConnection::sessionBus().asyncCall(message, 1000);
}

void KWinCursorSource::receiveReaction(const QString &reaction) {
    if (reaction == "left-down" || reaction == "left-up" || reaction == "right-down" ||
        reaction == "right-up" || reaction == "scroll")
        emit mouseReaction(reaction);
}

bool KWinCursorSource::beginFrames() {
    frameFd = memfd_create("catcursor-sprite", MFD_CLOEXEC | MFD_ALLOW_SEALING);
    if (frameFd < 0 || ftruncate(frameFd, CursorFrame::capacity) != 0 ||
        fcntl(frameFd, F_ADD_SEALS, F_SEAL_SHRINK | F_SEAL_GROW | F_SEAL_SEAL) < 0)
        return false;
    auto ptr = mmap(nullptr, CursorFrame::capacity, PROT_READ | PROT_WRITE, MAP_SHARED, frameFd, 0);
    if (ptr == MAP_FAILED) return false;
    frameBuffer = ptr;
    QDBusInterface bridge(kwinOwner, bridgePath, bridgeInterface);
    bridge.setTimeout(1500);
    QDBusReply<bool> response = bridge.call("beginFrames", QVariant::fromValue(QDBusUnixFileDescriptor(frameFd)));
    return response.isValid() && response.value();
}

bool KWinCursorSource::submit(const QImage &image, QRect bounds, QPointF origin, double dpr,
                             bool replace, bool yarn, QPointF ball) {
    if (!canSubmit() || bounds.isEmpty() || !image.rect().contains(bounds) ||
        bounds.width()>CursorFrame::maxDimension || bounds.height()>CursorFrame::maxDimension)
        return false;
    // Copy only the alpha bounding rectangle, with no full-screen image or socket payload.
    auto dest = static_cast<uchar *>(frameBuffer);
    const size_t row = size_t(bounds.width())*4;
    for (int y=0; y<bounds.height(); ++y)
        std::memcpy(dest + size_t(y)*row, image.constScanLine(bounds.y()+y)+bounds.x()*4, row);
    auto message = QDBusMessage::createMethodCall(kwinOwner, bridgePath, bridgeInterface, "submitFrame");
    message << bounds.width() << bounds.height() << origin.x() << origin.y() << dpr
            << replace << yarn << ball.x() << ball.y();
    pendingFrame = true;
    auto watcher = new QDBusPendingCallWatcher(QDBusConnection::sessionBus().asyncCall(message, 1000), this);
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, watcher] {
        QDBusPendingReply<bool> result = *watcher;
        pendingFrame = false;
        const bool ok = !result.isError() && result.value();
        emit frameAccepted(ok);
        watcher->deleteLater();
    });
    return true;
}
