#pragma once

#include <QDBusContext>
#include <QObject>
#include <QPointF>
#include <QImage>
#include "frameprotocol.h"
#include <QTemporaryDir>

// A session-local KWin script forwards only cursor positions through D-Bus.
// No input devices, keyboard events, screen capture, or cursor configuration.
class KWinCursorSource final : public QObject, protected QDBusContext {
    Q_OBJECT
    Q_CLASSINFO("D-Bus Interface", "local.CatCursor.Pointer")
    QTemporaryDir directory;
    QString kwinOwner;
    bool loaded = false;
    bool registered = false;
    bool nativeBridge = false;
    int frameFd = -1;
    void *frameBuffer = nullptr;
    bool pendingFrame = false;
    bool beginFrames();
public:
    explicit KWinCursorSource(QObject *parent = nullptr);
    ~KWinCursorSource() override;
    bool start();
    static bool isKDE();
    static bool bridgeAvailable();
    bool hasBridge() const { return nativeBridge; }
    bool canSubmit() const { return nativeBridge && frameBuffer && !pendingFrame; }
    bool submit(const QImage &image, QRect bounds, QPointF origin, double dpr, bool replace, bool yarn, QPointF ball);
    void renew(bool replace);
    void release();
signals:
    void moved(QPointF);
    void mouseReaction(const QString &);
    void frameAccepted(bool accepted);
public slots:
    Q_SCRIPTABLE bool sample(const QString &position);
private slots:
    void receiveReaction(const QString &reaction);
};
