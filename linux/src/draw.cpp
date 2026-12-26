#include "rig.h"
#include <QPainterPath>
#include <QPixmapCache>
#include <cmath>

/** @brief Keep the emoji and user image modes separate from the skeletal renderer. */
static void picture(QPainter &p, const QVariantMap &s, const Motion &m, double t) {
    p.save();
    if (t - m.roll < .36)
        p.rotate((t - m.roll) * 1000);
    if (m.held)
        p.scale(1, .85);
    auto file = s.value("image").toString();
    if (file.isEmpty()) {
        QFont font("Noto Color Emoji");
        font.setPixelSize(45);
        p.setFont(font);
        p.drawText(QRectF(-32, -32, 64, 64), Qt::AlignCenter, s.value("emoji").toString());
    } else {
        QPixmap image;
        if (!QPixmapCache::find(file, &image)) {
            image = QPixmap(file);
            if (!image.isNull())
                QPixmapCache::insert(file, image);
        }
        if (image.isNull())
            p.drawText(QPointF(), "?");
        else {
            auto size = image.size().scaled(56, 56, Qt::KeepAspectRatio);
            p.drawPixmap(QRect(-size.width() / 2, -size.height() / 2, size.width(), size.height()), image);
        }
    }
    p.restore();
}

/** @brief Draw the articulated character and transient reactions above its ears. */
void drawPet(QPainter &p, const QVariantMap &s, const Motion &m, double t) {
    p.setRenderHint(QPainter::Antialiasing);
    auto label = [&](QString text, double x, double y, int size, QColor color) {
        QFont font("Sans Serif");
        font.setBold(true);
        font.setPixelSize(size);
        QPainterPath path;
        path.addText(0, 0, font, text);
        path.translate(QPointF(x, y) - path.boundingRect().center());
        p.setPen(QPen(Qt::white, 2, Qt::SolidLine, Qt::RoundCap, Qt::RoundJoin));
        p.setBrush(color);
        p.drawPath(path);
        p.fillPath(path, color);
    };
    if (s.value("animal") == "picture")
        picture(p, s, m, t);
    else
        renderRig(p, s, m, t);
    if (t - m.voice < 1)
        label(s.value("word").toString().left(12), 0, -44, 10, Qt::black);
    else if (m.dizzy >= 0 && t - m.dizzy < 2.6)
        label("✦ ✧ ✦", 0, -28, 12, QColor("#eba619"));
    else if (t - m.last > s.value("idle").toDouble() && !m.held)
        label("z Z", 10, -14 - 4 * sin(t * 2), 10, Qt::black);
    else if (t - m.happy < 2)
        label("♥   ♥", 0, -42, 11, QColor("#ef4972"));
    auto hero = s.value("hero").toString();
    if (hero != "none" && (t - m.tap < .55 || t - m.last < .14)) {
        static const QMap<QString, QString> glyph = {{"lightning", "ϟ"}, {"fire", "♦"},   {"ice", "❄"},
                                                     {"quake", "◆"},     {"shadow", "●"}, {"stars", "★"}};
        for (int i = 0; i < 7; ++i) {
            double a = i * 6.28 / 7 + t * 2, r = 35 + 9 * sin(t * 10 + i);
            label(glyph.value(hero), r * cos(a), r * sin(a), 12, QColor("#" + s.value("accent").toString()));
        }
    }
}
