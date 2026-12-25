#include "backend.h"
#include <QRectF>
#include <gtest/gtest.h>
/** @brief Starting far from the origin must not trigger a reaction. */
TEST(Motion, StartupAndIdle) {
    Motion m;
    m.move({1800, 800}, 1);
    m.move(m.pos, 7);
    EXPECT_EQ(m.last, 1);
    EXPECT_TRUE(m.velocity.isNull());
}
/** @brief Only vigorous repeated reversals produce a fall. */
TEST(Motion, Reversals) {
    Motion m;
    for (int i = 0; i < 10; ++i)
        m.move({30. * i, 0}, i * .02);
    EXPECT_LT(m.dizzy, 0);
    for (int i = 0; i < 9; ++i)
        m.move({30. * (i % 2), 0}, .2 + i * .02);
    EXPECT_GT(m.dizzy, 0);
}
/** @brief Thrown yarn must remain reachable at every edge. */
TEST(Motion, Yarn) {
    Motion m;
    m.ball = {20, 20};
    m.speed = {-1000, -1000};
    for (int i = 0; i < 500; ++i) {
        m.bounce({200, 150}, .02);
        EXPECT_TRUE(QRectF(14, 14, 172, 122).contains(m.ball));
    }
    EXPECT_EQ(m.speed.y(), 0);
}
