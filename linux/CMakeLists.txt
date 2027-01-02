cmake_minimum_required(VERSION 3.21)
project(catcursor LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
find_package(LayerShellQt REQUIRED)
find_package(Qt6 REQUIRED COMPONENTS Multimedia)
find_package(GTest REQUIRED)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_AUTOMOC ON)
set(CMAKE_AUTORCC ON)
if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release)
endif()

find_package(Qt6 REQUIRED COMPONENTS Core Gui Network Qml Quick QuickControls2 DBus Test)

# Everything but main.cpp, shared by the app and the tests, so each source
# compiles once and a new file in src/ needs no line here.
file(GLOB catcursor_sources CONFIGURE_DEPENDS src/*.cpp src/*.h)
list(REMOVE_ITEM catcursor_sources ${CMAKE_SOURCE_DIR}/src/main.cpp)
add_library(catcursor_core STATIC ${catcursor_sources})
set(upstream "${CMAKE_CURRENT_SOURCE_DIR}/../windows")
add_custom_command(OUTPUT rig.inc shader.inc cat.frag
  COMMAND python "${CMAKE_CURRENT_SOURCE_DIR}/port.py" "${CMAKE_CURRENT_BINARY_DIR}"
  DEPENDS port.py "${upstream}/Pose.cs" "${upstream}/Rig.cs" "${upstream}/cat.hlsl")
target_sources(catcursor_core PRIVATE ${CMAKE_CURRENT_BINARY_DIR}/rig.inc ${CMAKE_CURRENT_BINARY_DIR}/shader.inc)
target_include_directories(catcursor_core PRIVATE ${CMAKE_CURRENT_BINARY_DIR})
target_link_libraries(catcursor_core PRIVATE epoxy)
find_path(GLM_INCLUDE_DIR glm/glm.hpp HINTS "${CMAKE_CURRENT_SOURCE_DIR}/.deps/glm" REQUIRED)
target_include_directories(catcursor_core PRIVATE "${GLM_INCLUDE_DIR}")
target_include_directories(catcursor_core PUBLIC src)
target_link_libraries(catcursor_core PUBLIC
  Qt6::Core Qt6::Gui Qt6::Network Qt6::Qml Qt6::Quick Qt6::QuickControls2 Qt6::DBus)
target_compile_options(catcursor_core PUBLIC -Wall -Wextra)
target_link_libraries(catcursor_core PUBLIC LayerShellQt::Interface Qt6::Multimedia)
file(GLOB sounds CONFIGURE_DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/../Sounds/*.wav")
qt_add_resources(catcursor_core voices PREFIX "/" BASE "${CMAKE_CURRENT_SOURCE_DIR}/../Sounds" FILES ${sounds})

add_executable(catcursor src/main.cpp src/resources.qrc)
target_link_libraries(catcursor PRIVATE catcursor_core)

# The tests load the real Main.qml, so they carry the resources too.
enable_testing()
add_executable(motion_tests tests/motion.cpp)
target_link_libraries(motion_tests PRIVATE catcursor_core GTest::gtest_main)
add_test(NAME motion COMMAND motion_tests)
add_executable(catcursor_tests tests/catcursor_tests.cpp src/resources.qrc)
target_link_libraries(catcursor_tests PRIVATE catcursor_core Qt6::Test)
add_test(NAME catcursor_tests COMMAND catcursor_tests)
set_tests_properties(catcursor_tests PROPERTIES ENVIRONMENT QT_QPA_PLATFORM=offscreen)

# `cmake --install build --prefix ~/.local` puts the app in the launcher
# before it is packaged; a package installs the same files under /usr.
include(GNUInstallDirs)
install(TARGETS catcursor RUNTIME DESTINATION ${CMAKE_INSTALL_BINDIR})
install(FILES share/catcursor.desktop DESTINATION ${CMAKE_INSTALL_DATADIR}/applications)
install(FILES share/catcursor.svg DESTINATION ${CMAKE_INSTALL_DATADIR}/icons/hicolor/scalable/apps)
install(FILES LICENSE DESTINATION ${CMAKE_INSTALL_DATADIR}/licenses/catcursor)

# Optional native KWin bridge, built against the exact installed KWin ABI.
# Never installed or enabled by the default app build.
option(CATCURSOR_KWIN_EFFECT "Build optional KDE Plasma cursor replacement effect" OFF)
if(CATCURSOR_KWIN_EFFECT)
  find_package(Qt6 REQUIRED COMPONENTS Widgets)
  find_package(KWin REQUIRED)
  add_library(catcursorbridge MODULE kwin-effect/bridge.cpp)
  target_link_libraries(catcursorbridge PRIVATE KWin::kwin Qt6::DBus)
  set_target_properties(catcursorbridge PROPERTIES PREFIX "" OUTPUT_NAME "catcursor_scene"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/plugins/kwin/effects/plugins")
  target_compile_options(catcursorbridge PRIVATE -Wall -Wextra)
endif()
if(CATCURSOR_KWIN_EFFECT)
  include(GNUInstallDirs)
  install(TARGETS catcursorbridge LIBRARY DESTINATION "${CMAKE_INSTALL_LIBDIR}/qt6/plugins/kwin/effects/plugins" COMPONENT kwin-effect EXCLUDE_FROM_ALL)
endif()
