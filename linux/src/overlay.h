#pragma once
#include "backend.h"
#include "kwincursor.h"
#include <memory>
#include <QElapsedTimer>
#include <QFile>
#include <QLocalSocket>
#include <QProcess>
#include <QRasterWindow>
#include <QSoundEffect>
#include <QTimer>

class Overlay final : public QRasterWindow {
    Backend &model;
    Motion motion;
    QElapsedTimer clock;
    QTimer timer;
    QLocalSocket ipc, events;
    std::unique_ptr<KWinCursorSource> kwin;
    bool kde = KWinCursorSource::isKDE();
    void updatePosition(QPointF position);
    QImage spriteImage;
    void submitSprite(const QVariantMap &settings);
    QString socketPath;
    QProcess guard, volumeEvents;
    double heartbeat = -1, lastQuery = -1, volumeChange = -1;
    bool replacing = false;
    void setReplacement(bool enable);
    QHash<QString, QSoundEffect *> sounds;
    QRect previous;
    double frame = 0, lastSound = -2;
    bool dirty = true, pending = false;
    int paintedFrames = 0;
    QByteArray reply;
    void play(QString name);
    void tick();
    void mouse(QFile *device);
    void query();
    void paintEvent(QPaintEvent *event) override;
    /** @brief Monotonic seconds since startup. */
    double now() const { return clock.elapsed() * .001; }

  public:
    /** @brief Create a noninteractive layer on the primary output. */
    explicit Overlay(Backend &backend);
    /** @brief Release the normal pointer before exiting. */
    ~Overlay() override;
    bool rendered() const { return paintedFrames > 0; }
};
