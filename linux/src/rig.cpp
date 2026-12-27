#include "rig.h"
#include <QRandomGenerator>
#include <array>
#include <bit>
#include <epoxy/egl.h>
#include <epoxy/gl.h>
#include <glm/glm.hpp>
#include <numbers>

namespace cat {
using V2 = glm::vec2;
using V3 = glm::vec3;
using V4 = glm::vec4;
using std::abs;
using std::cos;
using std::sin;
constexpr float PI = std::numbers::pi_v<float>;
/** @brief Match upstream single-precision arithmetic. */
float min(float x, float y) { return std::min(x, y); }
/** @brief Match upstream single-precision arithmetic. */
float max(float x, float y) { return std::max(x, y); }
/** @brief Bound joint movement. */
float clamp(float x, float a, float b) { return std::clamp(x, a, b); }
/** @brief Clamp a normalized parameter. */
float clamp01(float x) { return clamp(x, 0, 1); }
/** @brief Ease into and out of a transition. */
float smooth(float x) {
    float t = clamp01(x);
    return t * t * (3 - 2 * t);
}
/** @brief Return the periodic walking phase. */
float frac(float x) { return x - std::floor(x); }
/** @brief Take the short turn through a heading discontinuity. */
float wrapAngle(float x) { return std::remainder(x, 2 * PI); }
/** @brief Vary intervals between blinks and ear twitches. */
float randomRange(double a, double b) { return a + (b - a) * QRandomGenerator::global()->generateDouble(); }
/** @brief Convert an upstream RGB string into shader components. */
V4 vec(QString hex) {
    QColor c("#" + hex);
    return {c.redF(), c.greenF(), c.blueF(), 1};
}
enum class Act {
    idle,
    walk,
    run,
    sit,
    loading,
    sleep,
    wake,
    leftPaw,
    rightPaw,
    bothPaws,
    drag,
    fall,
    purr,
    stretch,
    meow,
    roll
};
enum class EyeMode { open, happy, closed, dizzy };
enum class Animal { cat, fox, bunny, bear, dog };
enum class Accessory { none, collar, bow, santa, cape };
enum class Part { body, neck, head, foreleg, forelow, hindleg, hindlow, paw, ear, tail, acc, white, muzzle };
struct Prim {
    V4 a, b, sh, up, info;
};
struct Uniforms {
    V4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, line, inner, acc, p1, p2, p3;
};
static_assert(sizeof(Prim) == 80 && sizeof(Uniforms) == 256);
struct RigFrame {
    std::vector<Prim> prims;
    Uniforms u;
    V2 head, earTop, paw;
};
struct Style {
    Animal animal;
    Accessory accessory;
    int pattern;
    QString fur, fur2, eye, pupil, outline, inner, accessoryColor;
    float chub, head, ears, tail, fluff, eyeSize, pupilSize, outlineWidth = 1;
    bool nose;
    /** @brief Translate the editor's named fields into the shader's stable indices. */
    explicit Style(const QVariantMap &s) {
        auto name = [&](const char *key) { return s.value(key).toString(); };
        animal = Animal(QStringList{"cat", "fox", "bunny", "bear", "dog"}.indexOf(name("animal")));
        accessory =
            Accessory(QStringList{"none", "collar", "bow", "santa", "cape"}.indexOf(name("accessory")));
        pattern =
            QStringList{"solid", "tabby", "tuxedo", "patches", "points", "spots", "suit", "hood"}.indexOf(
                name("pattern"));
        fur = name("fur");
        fur2 = name("fur2");
        eye = name("eye");
        pupil = name("pupil");
        outline = name("outline");
        inner = name("inner");
        accessoryColor = name("accessoryColor");
        chub = s.value("chub").toFloat();
        head = s.value("head").toFloat();
        ears = s.value("ears").toFloat();
        tail = s.value("tail").toFloat();
        fluff = s.value("fluff").toFloat();
        eyeSize = s.value("eyeSize").toFloat();
        pupilSize = s.value("pupilSize").toFloat();
        nose = s.value("nose").toBool();
    }
};
#include "rig.inc"
constexpr const char *fragment =
#include "shader.inc"
    ;
/** @brief Keep the offscreen shader separate from Qt Quick's graphics context. */
struct Scope {
    EGLDisplay display = eglGetCurrentDisplay();
    EGLContext context = eglGetCurrentContext();
    EGLSurface draw = eglGetCurrentSurface(EGL_DRAW), read = eglGetCurrentSurface(EGL_READ);
    EGLenum api = eglQueryAPI();
    EGLDisplay active;
    /** @brief Bind desktop OpenGL only while rendering a frame. */
    explicit Scope(EGLDisplay d) : active(d) { eglBindAPI(EGL_OPENGL_API); }
    /** @brief Give the render thread its previous context back. */
    ~Scope() {
        eglMakeCurrent(active, EGL_NO_SURFACE, EGL_NO_SURFACE, EGL_NO_CONTEXT);
        eglBindAPI(api);
        if (context)
            eglMakeCurrent(display, draw, read, context);
    }
};
class Renderer {
    EGLDisplay display = eglGetPlatformDisplayEXT(EGL_PLATFORM_SURFACELESS_MESA, nullptr, nullptr);
    EGLContext context{};
    GLuint program{}, buffers[2]{}, target{}, texture{}, vao{};
    /** @brief Fail clearly if the GPU cannot compile the translated shader. */
    void attach(GLenum kind, const char *source) {
        GLuint shader = glCreateShader(kind);
        glShaderSource(shader, 1, &source, nullptr);
        glCompileShader(shader);
        GLint ok;
        glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
        if (!ok) {
            char msg[2048]{};
            glGetShaderInfoLog(shader, sizeof(msg), nullptr, msg);
            qFatal("event=shader_failed reason=%s", msg);
        }
        glAttachShader(program, shader);
        glDeleteShader(shader);
    }
    /** @brief Make the offscreen context current. */
    void bind() {
        if (!eglMakeCurrent(display, EGL_NO_SURFACE, EGL_NO_SURFACE, context))
            qFatal("event=egl_bind_failed code=%x", eglGetError());
    }

  public:
    /** @brief Compile once per rendering thread. Only the small cat texture is read back. */
    Renderer() {
        if (!eglInitialize(display, nullptr, nullptr))
            qFatal("event=egl_init_failed");
        Scope scope(display);
        const EGLint attr[] = {EGL_CONTEXT_MAJOR_VERSION, 4, EGL_CONTEXT_MINOR_VERSION, 3, EGL_NONE};
        context = eglCreateContext(display, EGL_NO_CONFIG_KHR, EGL_NO_CONTEXT, attr);
        if (!context)
            qFatal("event=egl_context_failed code=%x", eglGetError());
        bind();
        program = glCreateProgram();
        attach(GL_VERTEX_SHADER, R"(#version 430 core
void main() { vec2 xy=vec2(gl_VertexID & 2,(gl_VertexID<<1)&2); gl_Position=vec4(xy*2.-1.,0.,1.); })");
        attach(GL_FRAGMENT_SHADER, fragment);
        glLinkProgram(program);
        GLint ok;
        glGetProgramiv(program, GL_LINK_STATUS, &ok);
        if (!ok)
            qFatal("event=shader_link_failed");
        glUseProgram(program);
        glGenVertexArrays(1, &vao);
        glBindVertexArray(vao);
        glGenBuffers(2, buffers);
        for (int i = 0; i < 2; ++i) {
            glBindBufferBase(GL_UNIFORM_BUFFER, i, buffers[i]);
            glBufferData(GL_UNIFORM_BUFFER, i ? 100 * sizeof(Prim) : sizeof(Uniforms), nullptr,
                         GL_STREAM_DRAW);
        }
        glGenFramebuffers(1, &target);
        glBindFramebuffer(GL_FRAMEBUFFER, target);
        glGenTextures(1, &texture);
        glBindTexture(GL_TEXTURE_2D, texture);
        glTexStorage2D(GL_TEXTURE_2D, 1, GL_RGBA8, 960, 880);
        glFramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, texture, 0);
        if (glCheckFramebufferStatus(GL_FRAMEBUFFER) != GL_FRAMEBUFFER_COMPLETE)
            qFatal("event=framebuffer_incomplete");
        qInfo("event=rig_ready gpu=%s", glGetString(GL_RENDERER));
    }
    /** @brief Destroy the unshared context and all graphics resources it owns. */
    ~Renderer() { eglDestroyContext(display, context); }
    /** @brief Read rows in shader order, which already has its origin at the top. */
    QImage render(RigFrame &frame, float scale) {
        Scope scope(display);
        bind();
        int w = std::ceil(240 * scale), h = std::ceil(220 * scale);
        frame.u.view.x = scale;
        frame.u.view.y = h;
        glBindBuffer(GL_UNIFORM_BUFFER, buffers[0]);
        glBufferSubData(GL_UNIFORM_BUFFER, 0, sizeof(Uniforms), &frame.u);
        glBindBuffer(GL_UNIFORM_BUFFER, buffers[1]);
        glBufferSubData(GL_UNIFORM_BUFFER, 0, frame.prims.size() * sizeof(Prim), frame.prims.data());
        glViewport(0, 0, w, h);
        glDrawArrays(GL_TRIANGLES, 0, 3);
        QImage image(w, h, QImage::Format_RGBA8888_Premultiplied);
        glReadPixels(0, 0, w, h, GL_RGBA, GL_UNSIGNED_BYTE, image.bits());
        if (auto error = glGetError())
            qFatal("event=render_failed code=%x", error);
        return image;
    }
};

/** @brief Avoid snapping the head and tail when the mouse changes direction. */
struct Player {
    Animator a{};
    double previous = -1, wake = -2;
    /** @brief Map Hyprland events to upstream poses and project them. */
    RigFrame next(const Style &style, const Motion &m, double t, double idle) {
        float dt = clamp(t - previous, .001, .1);
        bool moving = t - m.last < .125 && !m.velocity.isNull();
        float magnitude = std::hypot(m.velocity.x(), m.velocity.y());
        if (a.act == Act::sleep && moving)
            wake = t;
        Act act = Act::idle;
        if (m.dizzy >= 0 && t - m.dizzy < 2.6)
            act = Act::fall;
        else if (t - m.voice < 1.1)
            act = Act::meow;
        else if (t - m.roll < .48)
            act = Act::roll;
        else if (m.held && moving && t - m.tap > .18)
            act = Act::drag;
        else if (m.held || t - m.tap < .42)
            act = m.right ? Act::rightPaw : Act::leftPaw;
        else if (t - m.happy < 2)
            act = Act::purr;
        else if (t - wake < .55)
            act = Act::wake;
        else if (moving)
            act = magnitude > 8 ? Act::run : Act::walk;
        else if (t - m.last > idle)
            act = Act::sleep;
        else if (t - m.sit < 1.2 || t - m.last > idle * .65)
            act = Act::sit;
        float wanted = a.heading;
        if (moving)
            wanted = std::atan2(-m.velocity.y() / .62, m.velocity.x());
        else if (t - m.last > .28)
            wanted = cos(a.heading) < 0 ? -2.35f : -.8f;
        float turn = wrapAngle(wanted - a.heading);
        if (abs(turn) > 2.2 && sin(wanted) < .4 && sin(a.heading + turn / 2) > .1)
            turn -= turn > 0 ? 2 * PI : -2 * PI;
        auto delta = clamp(turn * (1 - std::exp(-18 * dt)), -15 * dt, 15 * dt);
        a.turnRate += (delta / dt - a.turnRate) * (1 - std::exp(-20 * dt));
        a.heading = wrapAngle(a.heading + delta);
        a.held = m.held;
        a.gait = act == Act::run ? 3.15f : 1.75f;
        a.play(act);
        if (!m.ready && moving) {
            a.heading = -2.35;
            a.turnRate = 0;
        }
        if (previous < 0 || !m.ready)
            a.seek(t);
        else
            a.step(dt);
        previous = t;
        return Rig::Build(a.pose, style, a.heading + a.spin(), a.eyes(), -1, a.time);
    }
};
} // namespace cat

/** @brief Render with the original camera, bone blending, eye highlights and shadows. */
void renderRig(QPainter &p, const QVariantMap &s, const Motion &m, double t) {
    thread_local cat::Renderer renderer;
    thread_local cat::Player live;
    cat::Player still;
    cat::Style style(s);
    auto &player = m.ready ? live : still;
    auto frame = player.next(style, m, t, s.value("idle").toDouble());
    if (m.ready) {
        // Keep the point in front of the leading paw as the animal turns.
        auto angle = player.a.heading;
        double x = -33 * std::cos(angle) * .64;
        double y = (33 * .42 * std::sin(angle) - 43) * .64;
        if (m.pos.y() < 72)
            y = 38;
        if (m.pos.x() < 40)
            x = 28;
        if (m.pos.x() > (m.viewportWidth > 0 ? m.viewportWidth : p.device()->width()) - 40)
            x = -28;
        p.translate(x, y);
    }
    float scale = std::clamp(float(p.deviceTransform().m11() * .64), .5f, 4.f);
    auto image = renderer.render(frame, scale);
    p.setRenderHint(QPainter::SmoothPixmapTransform);
    p.drawImage(QRectF(-120 * .64, -119 * .64, image.width() * .64 / scale, image.height() * .64 / scale),
                image);
}
