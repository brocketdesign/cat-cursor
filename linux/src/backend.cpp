#include "backend.h"
#include "kwincursor.h"
#include <QCoreApplication>
/** @brief Leave the event loop so the pointer guard restores the native cursor. */
void Backend::quitApp() { QCoreApplication::exit(0); }
#include <QColor>
#include <QFile>
#include <QJsonDocument>
#include <QRandomGenerator>
#include <QSettings>

/** @brief Keep tests and offscreen previews independent of personal settings. */
Backend::Backend(bool persist) : saving(persist), replacementAvailable(!KWinCursorSource::isKDE() || KWinCursorSource::bridgeAvailable()) {
    QFile file(":/styles.json");
    if (!file.open(QIODevice::ReadOnly))
        qFatal("event=presets_missing");
    styles = QJsonDocument::fromJson(file.readAll()).toVariant().toList();
    options = styles.first().toMap();
    options.insert(QVariantMap{{"size", 64},
                               {"volume", 0},
                               {"idle", 6},
                               {"yarn", false},
                               {"index", 0},
                               {"image", ""},
                               {"replace", supportsReplacement()}});
    if (saving) {
        QSettings prefs("CatCursor", KWinCursorSource::isKDE() ? "KDE" : "Hyprland");
        styles.append(prefs.value("custom").toList());
        options.insert(prefs.value("settings").toMap());
        if (!supportsReplacement()) options["replace"] = false;
    }
}
/** @brief Persist both the active design and named copies. */
void Backend::publish() {
    if (saving) {
        QSettings prefs("CatCursor", KWinCursorSource::isKDE() ? "KDE" : "Hyprland");
        prefs.setValue("custom", styles.mid(18));
        prefs.setValue("settings", options);
        prefs.sync();
        if (prefs.status() != QSettings::NoError)
            qCritical("event=save_failed");
    }
    emit changed();
}
/** @brief Return display names in the same order as the preset selector. */
QStringList Backend::names() const {
    QStringList result;
    for (const auto &style : styles)
        result << style.toMap().value("name").toString();
    return result;
}
/** @brief Ignore stale selections from a rebuilt model. */
void Backend::choose(int index) {
    if (index < 0 || index >= styles.size())
        return;
    options["image"] = "";
    options.insert(styles[index].toMap());
    options["index"] = index;
    publish();
}
/** @brief Apply one of the known controls. */
void Backend::set(const QString &key, QVariant value) {
    if ((key == "replace" && !supportsReplacement()) || !options.contains(key) || options[key] == value)
        return;
    options[key] = value;
    publish();
}
/** @brief Save only character fields so switching designs never changes volume. */
void Backend::saveStyle(QString name) {
    if (name.trimmed().isEmpty())
        return;
    auto copy = options;
    for (auto k : {"index", "volume", "idle", "size", "yarn", "replace"})
        copy.remove(k);
    copy["name"] = name.trimmed();
    styles.append(copy);
    choose(styles.size() - 1);
}
/** @brief Randomize color and silhouette using a known working character. */
void Backend::surprise() {
    auto *rng = QRandomGenerator::global();
    choose(rng->bounded(18));
    for (auto k : {"fur", "fur2", "eye", "accessoryColor"})
        options[k] = QColor::fromHsv(rng->bounded(360), 165, 240).name().mid(1);
    publish();
}
/** @brief Keep pause temporary across launches. */
void Backend::toggle() {
    enabled = !enabled;
    emit changed();
}
/** @brief Trigger the selected character's call. */
void Backend::speak() { emit meow(); }

bool Backend::supportsReplacement() const { return replacementAvailable; }
