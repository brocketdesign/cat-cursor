#pragma once
#include "backend.h"
#include <QPainter>
/** @brief Draw one pose in a local coordinate system centered on the cat. */
void drawPet(QPainter &p, const QVariantMap &s, const Motion &m, double t);
