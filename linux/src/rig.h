#pragma once
#include "draw.h"
/** @brief Project and shade a full articulated animal at the painter's resolution. */
void renderRig(QPainter &p,const QVariantMap &style,const Motion &m,double seconds);
