#pragma once
#include <QObject>
#include <QPointF>
#include <QVariantMap>

struct Motion {
    QPointF pos, velocity, ball, speed;
    double viewportWidth = 0;
    double last = 0, shake = 0, dizzy = -2, tap = -2, roll = -2, voice = -2, happy = -2, sit = -2;
    bool held = false, right = false, grabbed = false, ready = false;
    /** @brief Integrate pointer travel and accumulate quick reversals. */
    void move(QPointF next, double now);
    /** @brief Keep the yarn inside the output with damped bounces. */
    void bounce(QPointF limit, double dt);
};

class Backend : public QObject {
    Q_OBJECT
    Q_CLASSINFO("D-Bus Interface", "local.CatCursor")
    Q_PROPERTY(QVariantMap data READ data NOTIFY changed)
    Q_PROPERTY(QStringList names READ names NOTIFY changed)
    Q_PROPERTY(bool active READ active NOTIFY changed)
    Q_PROPERTY(bool supportsReplacement READ supportsReplacement CONSTANT)
  public:
    /** @brief Load presets, optionally restoring the user's preferences. */
    explicit Backend(bool persist = false);
    /** @brief Current merged character and cursor preferences. */
    QVariantMap data() const { return options; }
    /** @brief Available presets including user designs. */
    QStringList names() const;
    /** @brief Whether the cursor is enabled. */
    bool active() const { return enabled; }
    bool supportsReplacement() const;
    /** @brief Change a single preference. */
    Q_INVOKABLE void set(const QString &key, QVariant value);
    /** @brief Switch design while preserving cursor controls. */
    Q_INVOKABLE void choose(int index);
    /** @brief Generate a new palette. */
    Q_INVOKABLE void surprise();
    /** @brief Keep a copy of the current design. */
    Q_INVOKABLE void saveStyle(QString name);
    /** @brief Request a voice reaction. */
    Q_INVOKABLE void speak();
    /** @brief Exit even when window close is configured to hide the editor. */
    Q_INVOKABLE void quitApp();
  public slots:
    /** @brief Toggle the overlay for this session. */
    void toggle();
    /** @brief Bring the existing settings window forward. */
    void raiseStudio() { emit showRequested(); }
  signals:
    void showRequested();
    void changed();
    void meow();

  private:
    QVariantList styles;
    QVariantMap options;
    bool enabled = true, saving = false;
    bool replacementAvailable = false;
    void publish();
};
