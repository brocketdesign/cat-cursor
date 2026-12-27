#pragma once
#include <cstddef>
namespace CursorFrame {
constexpr int protocol = 2;
constexpr int maxDimension = 1024;
constexpr std::size_t capacity = std::size_t(maxDimension) * maxDimension * 4;
}
