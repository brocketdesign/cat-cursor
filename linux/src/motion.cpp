#include "backend.h"
#include <cmath>
/** @brief A quick reversal counts as shaking, straight travel does not. */
void Motion::move(QPointF next, double now) {
    if (ready && next == pos)
        return;
    double dt = now - last;
    QPointF delta = ready ? next - pos : QPointF();
    shake *= std::exp(-dt * 3);
    if (dt < .18 && QPointF::dotProduct(delta, velocity) < -12) {
        shake += std::min(1.0, delta.manhattanLength() / 16);
        if (shake > 1.3)
            happy = now;
        if (shake > 3.1) {
            dizzy = now;
            shake = 0;
        }
    }
    velocity = delta;
    pos = next;
    last = now;
    ready = true;
}
/** @brief Let a thrown ball settle instead of bouncing forever. */
void Motion::bounce(QPointF limit, double dt) {
    speed.ry() += 880 * dt;
    ball += speed * dt;
    for (int i = 0; i < 2; ++i) {
        double &x = i ? ball.ry() : ball.rx();
        double &v = i ? speed.ry() : speed.rx();
        double edge = i ? limit.y() : limit.x();
        if (x < 14 || x > edge - 14) {
            x = std::clamp(x, 14., edge - 14);
            v = std::abs(v) < 45 ? 0 : -v * .68;
        }
    }
    speed.rx() *= std::exp(-1.3 * dt);
}
