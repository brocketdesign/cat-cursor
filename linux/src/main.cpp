#include "draw.h"
#include "overlay.h"
#include <QDBusConnection>
#include <cstdio>
#include <QDBusMessage>
#include <QDBusInterface>
#include <QDBusReply>
#include <QQuickPaintedItem>

#include <QGuiApplication>
#include <QIcon>
#include <QKeySequence>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQuickStyle>
#include <QQuickWindow>
#include <QTimer>
#include <QUrl>

#include "backend.h"
#include "theme.h"
#include "translator.h"

class Preview : public QQuickPaintedItem {
    Q_OBJECT
    QImage portrait;

  public:
    /** @brief Render outside Qt Quick's graphics context to avoid competing GPU bindings. */
    void refresh(const QVariantMap &design) {
        portrait = QImage(304, 304, QImage::Format_ARGB32_Premultiplied);
        portrait.fill(Qt::transparent);
        QPainter p(&portrait);
        p.translate(152, 152);
        p.scale(3.9, 3.9);
        Motion m;
        m.last = .4;
        m.velocity = {-3, 3};
        drawPet(p, design, m, .4);
        p.end();
        update();
    }
    /** @brief Qt synchronizes the prepared image before scene graph painting. */
    void paint(QPainter *p) override {
        p->setRenderHint(QPainter::SmoothPixmapTransform);
        p->drawImage(boundingRect(), portrait);
    }
};


// Loading the optional native effect is reversible and session-local.
// A pre-existing user-loaded effect is never unloaded by this app.
class KWinEffectSession {
    bool owned = false;
public:
    explicit KWinEffectSession(bool enabled) {
        if (!enabled || !KWinCursorSource::isKDE())
            return;
        QDBusInterface effects("org.kde.KWin", "/Effects", "org.kde.kwin.Effects");
        effects.setTimeout(1500);
        if (!effects.isValid()) return;
        const QDBusReply<bool> loaded = effects.call("isEffectLoaded", "catcursor_scene");
        if (!loaded.isValid() || loaded.value()) return;
        const QDBusReply<bool> supported = effects.call("isEffectSupported", "catcursor_scene");
        if (!supported.isValid() || !supported.value()) return;
        const QDBusReply<bool> result = effects.call("loadEffect", "catcursor_scene");
        owned = result.isValid() && result.value();
    }
    ~KWinEffectSession() {
        if (!owned) return;
        QDBusInterface effects("org.kde.KWin", "/Effects", "org.kde.kwin.Effects");
        effects.setTimeout(1500);
        effects.call("unloadEffect", "catcursor_scene");
    }
};

/** @brief Share one overlay between launcher invocations. */
int main(int argc, char *argv[]) {
    QGuiApplication app(argc, argv);
    app.setApplicationName("catcursor");
    app.setApplicationVersion("0.1.0");

    // Matches the window to catcursor.desktop, so the compositor (Wayland app_id)
    // and the launcher pick up the installed icon. The compiled-in copy covers
    // a run from build/, and needs qt6-svg's icon engine.
    app.setDesktopFileName("catcursor");
    app.setWindowIcon(QIcon::fromTheme("catcursor", QIcon(":/catcursor.svg")));

    QQuickStyle::setStyle("Material");

    // Installed before anything is translated, and every qsTr() binding is
    // re-evaluated when the Omarchy language changes.
    Translator translator;
    app.installTranslator(&translator);

    Theme theme;
    bool live = !qEnvironmentVariableIsSet("OMARCHY_LOOK_SCREENSHOT");
    const bool smoke = app.arguments().contains("--smoke-test");
    if (live && !KWinCursorSource::isKDE() && qEnvironmentVariableIsEmpty("HYPRLAND_INSTANCE_SIGNATURE")) {
        std::fprintf(stderr, "Cat Cursor: this Linux build supports KDE Plasma Wayland and Hyprland.\n");
        return 2;
    }
    auto bus = QDBusConnection::sessionBus();
    const QString service = "local.CatCursor";
    if (live && !bus.registerService(service)) {
        if (smoke) { std::fprintf(stderr, "event=desktop_smoke_service_busy\n"); return 3; }
        QString action = app.arguments().contains("--toggle") ? "toggle" : "raiseStudio";
        auto reply = bus.call(QDBusMessage::createMethodCall(service, "/Studio", "local.CatCursor", action));
        if (reply.type() == QDBusMessage::ErrorMessage) {
            qCritical() << reply.errorMessage();
            return 1;
        }
        return 0;
    }
    KWinEffectSession effect(live && !app.arguments().contains("--no-native"));
    Backend backend(live && !smoke);

    QQmlApplicationEngine engine;
    QObject::connect(&translator, &Translator::changed, &engine, &QQmlEngine::retranslate);
    engine.rootContext()->setContextProperty("translator", &translator);
    engine.rootContext()->setContextProperty("theme", &theme);
    engine.rootContext()->setContextProperty("backend", &backend);
    engine.load(QUrl("qrc:/Main.qml"));
    if (engine.rootObjects().isEmpty())
        return 1;
    auto panel = engine.rootObjects().first()->findChild<QQuickItem *>("portrait");
    Preview preview;
    preview.setParentItem(panel);
    preview.setSize({152, 152});
    preview.refresh(backend.data());
    QObject::connect(&backend, &Backend::changed, &preview, [&] { preview.refresh(backend.data()); });
    std::unique_ptr<Overlay> overlay;
    if (live) {
        auto window = qobject_cast<QQuickWindow *>(engine.rootObjects().first());
        QObject::connect(&backend, &Backend::showRequested, window, [window] {
            window->showNormal();
            window->raise();
            window->requestActivate();
        });
        if (!bus.registerObject("/Studio", &backend, QDBusConnection::ExportAllSlots))
            return 1;
        overlay = std::make_unique<Overlay>(backend);
        if (app.arguments().contains("--background") || app.arguments().contains("--toggle") || smoke)
            window->hide();
        if (smoke) {
            QTimer::singleShot(5000, &app, [&overlay] {
                const bool ok = overlay && overlay->rendered();
                std::fprintf(stderr, "event=desktop_smoke_result success=%d\n", int(ok));
                QCoreApplication::exit(ok ? 0 : 2);
            });
        }
    }

    // `omarchy agent look app` runs the app offscreen with these set, to see
    // the window without a display: size it to OMARCHY_LOOK_SIZE when given,
    // press the keys in OMARCHY_LOOK_KEYS through the window's Shortcuts,
    // save it once it has settled, and quit.
    if (const QString shot = qEnvironmentVariable("OMARCHY_LOOK_SCREENSHOT"); !shot.isEmpty()) {
        const QStringList size = qEnvironmentVariable("OMARCHY_LOOK_SIZE").split('x');
        if (auto *window = qobject_cast<QQuickWindow *>(engine.rootObjects().constFirst());
            window && size.size() == 2)
            window->resize(size[0].toInt(), size[1].toInt());
        const QStringList keys = qEnvironmentVariable("OMARCHY_LOOK_KEYS").split(' ', Qt::SkipEmptyParts);
        for (int i = 0; i < keys.size(); ++i) {
            QTimer::singleShot(800 + i * 300, &app, [&engine, key = QKeySequence(keys[i])] {
                for (QObject *shortcut : engine.rootObjects().constFirst()->findChildren<QObject *>()) {
                    if (qstrcmp(shortcut->metaObject()->className(), "QQuickShortcut") == 0 &&
                        shortcut->property("enabled").toBool() &&
                        QKeySequence(shortcut->property("sequence").toString()) == key) {
                        QMetaObject::invokeMethod(shortcut, "activated");
                        break;
                    }
                }
            });
        }
        const int delay = qEnvironmentVariableIsSet("OMARCHY_LOOK_DELAY_MS")
                              ? qEnvironmentVariableIntValue("OMARCHY_LOOK_DELAY_MS")
                              : 1500;
        QTimer::singleShot(800 + keys.size() * 300 + delay, &app, [&engine, shot] {
            if (auto *window = qobject_cast<QQuickWindow *>(engine.rootObjects().constFirst()))
                window->grabWindow().save(shot);
            QCoreApplication::exit(0);
        });
    }

    return app.exec();
}
#include "main.moc"
